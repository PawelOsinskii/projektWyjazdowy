using Api.Data;
using Api.External;
using Domain;
using Microsoft.Extensions.Caching.Memory;

namespace Api.Endpoints;

/// <summary>Kursy walut wyjazdu: z NBP albo wpisane ręcznie.</summary>
public static class RateEndpoints
{
    public static void MapRateEndpoints(this IEndpointRouteBuilder app)
    {
        var rates = app.MapGroup("/api/trips/{tripId:guid}/rates");

        // Pobiera kursy z NBP: podane waluty albo wszystkie użyte w kosztach i już dodane.
        rates.MapPost("/nbp", async (Guid tripId, NbpRefreshInput n, Db db, INbpRates nbp, IMemoryCache cache, CancellationToken ct) =>
        {
            if (await db.LoadTrip(tripId) is not { } t) return Validation.NotFound("wyjazd");
            var codes = (n.Codes is { Length: > 0 } ? n.Codes.Select(Currencies.Normalize)
                : Currencies.Used(t).Concat(t.Rates.Select(r => r.Code))).Where(c => c != Currencies.Pln).Distinct().ToList();
            var unknown = codes.FirstOrDefault(c => !Currencies.IsKnown(c));
            if (unknown is not null) return new Validation().Error("codes", $"Nieznana waluta {unknown}.").Problem();
            if (codes.Count == 0) return new Validation().Error("codes", "Wyjazd nie ma kosztów w obcej walucie.").Problem();
            try
            {
                foreach (var code in codes)
                {
                    var r = await Fetch(code, nbp, cache, ct);
                    Currencies.SetRate(t, code, r.Rate, r.Date);
                }
            }
            catch (ExternalServiceException e) { return e.ToProblem(); }
            await db.SaveChangesAsync(ct);
            return Results.Ok(await db.Details(t));
        });

        // Kurs wpisany ręcznie (np. kurs kantoru) – działa też offline (kolejka zmian).
        rates.MapPut("/{code}", async (Guid tripId, string code, RateInput n, Db db) =>
        {
            if (await db.LoadTrip(tripId) is not { } t) return Validation.NotFound("wyjazd");
            code = Currencies.Normalize(code);
            var v = new Validation();
            if (!Currencies.IsKnown(code) || code == Currencies.Pln) v.Error("code", "Nieznana waluta.");
            if (n.Rate is not > 0 || n.Rate > 100_000 || decimal.Round(n.Rate.Value, 6) != n.Rate)
                v.Error("rate", "Kurs musi być większy od zera (najwyżej 6 miejsc po przecinku).");
            if (!v.IsValid) return v.Problem();
            Currencies.SetRate(t, code, n.Rate!.Value, null);
            await db.SaveChangesAsync();
            return Results.Ok(await db.Details(t));
        });

        rates.MapDelete("/{code}", async (Guid tripId, string code, Db db) =>
        {
            if (await db.LoadTrip(tripId) is not { } t) return Validation.NotFound("wyjazd");
            code = Currencies.Normalize(code);
            if (Currencies.Used(t).Contains(code))
                return new Validation().Error("code", $"Waluta {code} jest używana w kosztach – najpierw zmień ich walutę.").Problem();
            t.Rates.RemoveAll(r => r.Code == code);
            await db.SaveChangesAsync();
            return Results.Ok(await db.Details(t));
        });
    }

    /// <summary>Kurs z NBP z pamięcią na godzinę (NBP publikuje tabelę raz dziennie).</summary>
    internal static async Task<NbpRate> Fetch(string code, INbpRates nbp, IMemoryCache cache, CancellationToken ct) =>
        (await cache.GetOrCreateAsync($"nbp:{code}", async e =>
        {
            e.AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(1);
            return await nbp.Mid(code, ct);
        }))!;

    /// <summary>
    /// Przed zapisem kosztu w obcej walucie: gdy wyjazd nie ma jej kursu, pobiera go z NBP.
    /// null – w porządku; inaczej błąd walidacji przy polu waluty.
    /// </summary>
    internal static async Task<IResult?> EnsureRate(Trip t, string currency, INbpRates nbp, IMemoryCache cache, CancellationToken ct)
    {
        if (Currencies.RateOf(t, currency) is not null) return null;
        try
        {
            var r = await Fetch(currency, nbp, cache, ct);
            Currencies.SetRate(t, currency, r.Rate, r.Date);
            return null;
        }
        catch (ExternalServiceException e)
        {
            return new Validation().Error("currency", $"Brak kursu {currency}: {e.Message} (Ustawienia → Waluty).").Problem();
        }
    }
}
