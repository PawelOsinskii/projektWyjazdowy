using Api.Data;
using Api.Endpoints;
using Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Api.External;

/// <summary>
/// Codziennie od 12:00 (czasu polskiego – NBP publikuje tabelę A ok. 11:45–12:15) odświeża kursy z NBP w wyjazdach,
/// które się jeszcze nie skończyły. Kursy wpisane ręcznie zostają. Gdy NBP podaje jeszcze wczorajszą tabelę
/// (w dzień roboczy), próbuje ponownie co 30 minut do 16:00.
/// </summary>
public class NbpDailyRefresh(IServiceScopeFactory scopes, TimeProvider clock, ILogger<NbpDailyRefresh> log) : BackgroundService
{
    public static readonly TimeOnly From = new(12, 0);
    static readonly TimeOnly RetryUntil = new(16, 0);
    static readonly TimeZoneInfo Poland = TimeZoneInfo.FindSystemTimeZoneById("Europe/Warsaw");
    DateOnly done;

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            var now = TimeZoneInfo.ConvertTime(clock.GetUtcNow(), Poland);
            var today = DateOnly.FromDateTime(now.DateTime);
            var time = TimeOnly.FromDateTime(now.DateTime);
            if (done != today && time >= From)
            {
                try
                {
                    using var scope = scopes.CreateScope();
                    var r = await Run(scope.ServiceProvider.GetRequiredService<Db>(), scope.ServiceProvider.GetRequiredService<INbpRates>(),
                        scope.ServiceProvider.GetRequiredService<IMemoryCache>(), today, stop);
                    log.LogInformation("Kursy NBP: odświeżono {Updated}, nieaktualne {Stale}, błędy {Failed}.", r.Updated, r.Stale, r.Failed);
                    var weekday = today.DayOfWeek is not DayOfWeek.Saturday and not DayOfWeek.Sunday;
                    if (!(weekday && (r.Stale > 0 || r.Failed > 0) && time < RetryUntil)) done = today;
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    log.LogWarning(e, "Nie udało się odświeżyć kursów NBP.");
                }
            }
            try { await Task.Delay(TimeSpan.FromMinutes(30), clock, stop); } catch (OperationCanceledException) { }
        }
    }

    public record Result(int Updated, int Stale, int Failed);

    /// <summary>Jedno odświeżenie: każdą walutę pobiera z NBP raz (z pominięciem pamięci podręcznej) i ustawia we wszystkich wyjazdach.</summary>
    public static async Task<Result> Run(Db db, INbpRates nbp, IMemoryCache cache, DateOnly today, CancellationToken ct = default)
    {
        var trips = await db.Trips.WithEverything().ToListAsync(ct);
        var due = trips.SelectMany(t => Currencies.ToRefresh(t, today).Select(r => (Trip: t, Rate: r))).ToList();
        int updated = 0, stale = 0, failed = 0;
        foreach (var code in due.Select(x => x.Rate.Code).Distinct())
        {
            NbpRate fresh;
            try { fresh = await nbp.Mid(code, ct); }
            catch (ExternalServiceException) { failed++; continue; }
            cache.Set($"nbp:{code}", fresh, TimeSpan.FromHours(1));
            if (fresh.Date < today) stale++;
            foreach (var (t, r) in due.Where(x => x.Rate.Code == code))
                if (r.Rate != fresh.Rate || r.NbpDate != fresh.Date)
                {
                    Currencies.SetRate(t, code, fresh.Rate, fresh.Date);
                    updated++;
                }
        }
        await db.SaveChangesAsync(ct);
        return new(updated, stale, failed);
    }
}
