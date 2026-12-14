using System.Globalization;
using System.Text.Json;
using Domain;

namespace Api.External;

/// <summary>Pogoda z Open-Meteo (darmowe, bez klucza): archiwum dzienne i prognoza do 16 dni.</summary>
public interface IWeather
{
    Task<IReadOnlyList<DailyWeather>?> Archive(double lat, double lon, DateOnly from, DateOnly to, CancellationToken ct = default);
    Task<IReadOnlyList<DailyWeather>?> Forecast(double lat, double lon, DateOnly from, DateOnly to, CancellationToken ct = default);
}

public class OpenMeteoWeather(HttpClient http, ILogger<OpenMeteoWeather> log) : IWeather
{
    static string D(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    static string C(double v) => Math.Round(v, 3).ToString(CultureInfo.InvariantCulture);

    public Task<IReadOnlyList<DailyWeather>?> Archive(double lat, double lon, DateOnly from, DateOnly to, CancellationToken ct = default) =>
        Get($"https://archive-api.open-meteo.com/v1/archive?latitude={C(lat)}&longitude={C(lon)}&start_date={D(from)}&end_date={D(to)}"
            + "&daily=temperature_2m_max,temperature_2m_min,precipitation_sum&timezone=auto", ct);

    public Task<IReadOnlyList<DailyWeather>?> Forecast(double lat, double lon, DateOnly from, DateOnly to, CancellationToken ct = default) =>
        Get($"https://api.open-meteo.com/v1/forecast?latitude={C(lat)}&longitude={C(lon)}&start_date={D(from)}&end_date={D(to)}"
            + "&daily=weather_code,temperature_2m_max,temperature_2m_min,precipitation_probability_max&timezone=auto", ct);

    async Task<IReadOnlyList<DailyWeather>?> Get(string url, CancellationToken ct)
    {
        try
        {
            using var r = await http.GetAsync(url, ct);
            if (!r.IsSuccessStatusCode) { log.LogWarning("Open-Meteo: {Status}", (int)r.StatusCode); return null; }
            using var doc = JsonDocument.Parse(await r.Content.ReadAsStreamAsync(ct));
            return Parse(doc.RootElement);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            log.LogWarning(e, "Open-Meteo niedostępne");
            return null;
        }
    }

    /// <summary>Odczyt sekcji „daily” (tablice równoległe; brak wartości – null).</summary>
    public static IReadOnlyList<DailyWeather> Parse(JsonElement root)
    {
        if (!root.TryGetProperty("daily", out var d) || !d.TryGetProperty("time", out var time)) return [];
        double? Num(string name, int i) =>
            d.TryGetProperty(name, out var a) && a.ValueKind == JsonValueKind.Array && i < a.GetArrayLength()
                && a[i].ValueKind == JsonValueKind.Number ? a[i].GetDouble() : null;
        var list = new List<DailyWeather>();
        for (var i = 0; i < time.GetArrayLength(); i++)
        {
            if (!DateOnly.TryParseExact(time[i].GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) continue;
            list.Add(new(date, Num("temperature_2m_max", i), Num("temperature_2m_min", i), Num("precipitation_sum", i),
                Num("weather_code", i) is { } c ? (int)c : null, Num("precipitation_probability_max", i) is { } p ? (int)Math.Round(p) : null));
        }
        return list;
    }
}
