using Api.Data;
using Api.External;
using Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Api.Endpoints;

public record ForecastDayDto(DateOnly Date, string Day, string Icon, string Text, int? Max, int? Min, int? RainChance);

/// <summary>Pogoda pobytu: „forecast” (dni z prognozy), „climate” (typowa pogoda z lat ubiegłych) albo „none” (brak danych).</summary>
public record WeatherPlaceDto(string Name, DateOnly From, DateOnly To, string Mode, string? ClimateText, IReadOnlyList<ForecastDayDto> Days);

public record WeatherDto(IReadOnlyList<WeatherPlaceDto> Places);

public static class WeatherEndpoints
{
    public static void MapWeatherEndpoints(this WebApplication app)
    {
        app.MapGet("/api/trips/{tripId:guid}/weather", async (Guid tripId, Db db, IWeather weather, IMemoryCache cache) =>
        {
            if (await db.LoadTrip(tripId) is not { } t) return Validation.NotFound("wyjazd");
            return Results.Ok(await For(t, db.Today, weather, cache));
        });

        app.MapGet("/api/panel/{token}/trips/{tripId:guid}/weather", async (string token, Guid tripId, Db db, IWeather weather, IMemoryCache cache) =>
        {
            if (await PanelEndpoints.Find(db, token) is not { } person
                || await db.Trips.AsNoTracking().Include(t => t.Hotels).Include(t => t.PlanItems)
                    .FirstOrDefaultAsync(t => t.Id == tripId && (t.Participants.Any(p => p.PersonId == person.Id)
                        || (t.Organized && t.ShowToGuests))) is not { } t)
                return Results.Problem(statusCode: 404, title: "Nie znaleziono wyjazdu.");
            return Results.Ok(await For(t, db.Today, weather, cache));
        }).AllowAnonymous();   // panel uczestnika – wejście z osobistego linku, bez logowania
    }

    internal static async Task<WeatherDto> For(Trip t, DateOnly today, IWeather weather, IMemoryCache cache)
    {
        var list = new List<WeatherPlaceDto>();
        foreach (var p in TripWeather.Places(t).Where(p => !TripWeather.IsPast(p, today)))
        {
            var at = $"{p.Latitude:F2}:{p.Longitude:F2}";
            if (TripWeather.ForecastRange(p, today) is { } r)
            {
                var days = await Cached(cache, $"forecast:{at}:{r.From}:{r.To}:{today}", TimeSpan.FromHours(3),
                    () => weather.Forecast(p.Latitude, p.Longitude, r.From, r.To));
                list.Add(days is { Count: > 0 }
                    ? new(p.Name, p.From, p.To, "forecast", null, TripWeather.Forecast(days)
                        .Select(d => new ForecastDayDto(d.Date, TripWeather.Day(d.Date), d.Icon, d.Text, d.Max, d.Min, d.RainChance)).ToList())
                    : new(p.Name, p.From, p.To, "none", null, []));
            }
            else
            {
                var (from, to) = TripWeather.ArchiveRange(p);
                var history = await Cached(cache, $"climate:{at}:{from}:{to}", TimeSpan.FromDays(7),
                    () => weather.Archive(p.Latitude, p.Longitude, from, to));
                var climate = history is null ? null : TripWeather.Climate(p, history);
                list.Add(new(p.Name, p.From, p.To, climate is null ? "none" : "climate", climate?.Text, []));
            }
        }
        return new(list);
    }

    /// <summary>Wyniki w pamięci API (oszczędza zapytania); błędów nie zapamiętujemy.</summary>
    static async Task<IReadOnlyList<DailyWeather>?> Cached(IMemoryCache cache, string key, TimeSpan ttl, Func<Task<IReadOnlyList<DailyWeather>?>> load)
    {
        if (cache.TryGetValue(key, out IReadOnlyList<DailyWeather>? hit)) return hit;
        var value = await load();
        if (value is not null) cache.Set(key, value, ttl);
        return value;
    }
}
