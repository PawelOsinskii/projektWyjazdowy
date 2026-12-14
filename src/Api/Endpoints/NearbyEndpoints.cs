using Api.Data;
using Api.External;
using Domain;
using Microsoft.Extensions.Caching.Memory;

namespace Api.Endpoints;

/// <summary>Atrakcje w pobliżu hotelu, punktu planu albo wpisanego miejsca (Geoapify Places, dane OpenStreetMap).</summary>
public static class NearbyEndpoints
{
    static string Key(NearbyKind k) => char.ToLowerInvariant(k.ToString()[0]) + k.ToString()[1..];

    public static void MapNearbyEndpoints(this IEndpointRouteBuilder app)
    {
        var nearby = app.MapGroup("/api/trips/{tripId:guid}/nearby");

        nearby.MapGet("/", async (Guid tripId, DateOnly? day, Db db) =>
            await db.LoadTrip(tripId) is { } t
                ? Results.Ok(new NearbySetupDto(
                    Nearby.Origins(t, day).Select(o => new NearbyOriginDto(o.Label, o.Latitude, o.Longitude, o.Source)),
                    Enum.GetValues<NearbyKind>().Select(k => new NearbyKindDto(Key(k), Nearby.Label(k))),
                    Nearby.RadiusesKm))
                : Validation.NotFound("wyjazd"));

        nearby.MapPost("/", async (Guid tripId, NearbyInput n, Db db, IPlaceSearch places, IWikipedia wiki, IMemoryCache cache, CancellationToken ct) =>
        {
            if (await db.LoadTrip(tripId) is not { } t) return Validation.NotFound("wyjazd");
            var v = new Validation();
            if (n.Latitude is not (>= -90 and <= 90) || n.Longitude is not (>= -180 and <= 180))
                v.Error("latitude", "Wybierz miejsce, od którego szukać.");
            if (n.RadiusKm is not { } radius || !Nearby.RadiusesKm.Contains(radius))
                v.Error("radiusKm", "Wybierz odległość.");
            var kinds = new List<NearbyKind>();
            foreach (var k in n.Kinds ?? [])
                if (Enum.GetValues<NearbyKind>().FirstOrDefault(x => Key(x) == k) is var kind && Key(kind) == k) kinds.Add(kind);
                else v.Error("kinds", "Nieznany rodzaj atrakcji.");
            if (kinds.Count == 0 && v.IsValid) v.Error("kinds", "Zaznacz co najmniej jeden rodzaj.");
            if (!v.IsValid) return v.Problem();

            var (lat, lon, km) = (n.Latitude!.Value, n.Longitude!.Value, n.RadiusKm!.Value);
            // Osobne zapytanie dla każdego rodzaju – inaczej np. setki zabytków w centrum wypierają winiarnie i stadiony.
            // Te same wyszukiwania (punkt do ~100 m) przez dobę z pamięci – oszczędza darmowy limit.
            async Task<IReadOnlyList<NearbyPlace>> ForKind(NearbyKind kind) =>
                (await cache.GetOrCreateAsync($"nearby:{lat:F3}:{lon:F3}:{km}:{Key(kind)}", async e =>
                {
                    e.AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(24);
                    return await places.Nearby(lat, lon, km * 1000, Nearby.Categories(kind), ct);
                }))!;
            List<NearbyPlace> found;
            try { found = (await Task.WhenAll(kinds.Distinct().Select(ForKind))).SelectMany(x => x).ToList(); }
            catch (ExternalServiceException e) { return e.ToProblem(); }

            var results = Nearby.Results(t, lat, lon, km, kinds, found);
            var info = await WikiInfos(results.Select(r => r.Place), wiki, cache, ct);
            return Results.Ok(results.Select(r =>
            {
                var w = info.GetValueOrDefault(r.Place.Wikidata ?? "");
                var article = w?.Article ?? Wiki.Parse(r.Place.Wikipedia);
                return new NearbyResultDto(
                    r.Place.Name, r.Place.Address, r.Place.Latitude, r.Place.Longitude, Key(r.Kind), Nearby.Label(r.Kind),
                    TripDetails.CamelName(Nearby.PlanKind(r.Kind)), Math.Round(r.DistanceKm, 2), Nearby.DistanceText(r.DistanceKm), r.InPlan,
                    r.Place.Website, r.Place.OpeningHours,
                    TripPlan.MapsLink(new Hotel { Latitude = r.Place.Latitude, Longitude = r.Place.Longitude }),
                    w?.Description, article?.Lang, article?.Title);
            }));
        });

        // Pełniejszy opis atrakcji (wstęp artykułu i zdjęcie) – na żądanie, z pamięci przez tydzień.
        app.MapGet("/api/wiki/summary", async (string? lang, string? title, IWikipedia wiki, IMemoryCache cache, CancellationToken ct) =>
        {
            if (Wiki.Parse($"{lang}:{title}") is not { } article || article.Title.Length > 300)
                return new Validation().Error("title", "Nieznany artykuł.").Problem();
            var s = await cache.GetOrCreateAsync($"wiki:{article.Lang}:{article.Title}", async e =>
            {
                e.AbsoluteExpirationRelativeToNow = TimeSpan.FromDays(7);
                return await wiki.Summary(article, ct);
            });
            return s is null ? Results.Problem(statusCode: 404, title: "Wikipedia nie ma opisu tego miejsca.")
                : Results.Ok(new WikiSummaryDto(s.Title, s.Extract, s.ImageUrl, s.Url));
        });
    }

    /// <summary>Krótkie opisy i artykuły z Wikidanych (jedno zapytanie na 50 miejsc, w pamięci przez tydzień); błąd – bez opisów.</summary>
    static async Task<Dictionary<string, WikiInfo>> WikiInfos(IEnumerable<NearbyPlace> places, IWikipedia wiki, IMemoryCache cache, CancellationToken ct)
    {
        var byId = places.Where(p => Wiki.IsWikidataId(p.Wikidata)).GroupBy(p => p.Wikidata!).ToDictionary(g => g.Key, g => g.First());
        var result = new Dictionary<string, WikiInfo>();
        var missing = new List<string>();
        foreach (var id in byId.Keys)
            if (cache.TryGetValue($"wikidata:{id}", out WikiInfo? cached) && cached is not null) result[id] = cached;
            else missing.Add(id);
        if (missing.Count == 0) return result;
        try
        {
            var entities = await wiki.Entities(missing, ct);
            foreach (var id in missing)
            {
                var info = entities.TryGetValue(id, out var e)
                    ? new WikiInfo(e.Description, Wiki.Pick(e.Sitelinks, byId[id].Wikipedia))
                    : new WikiInfo(null, Wiki.Parse(byId[id].Wikipedia));
                cache.Set($"wikidata:{id}", info, TimeSpan.FromDays(7));
                result[id] = info;
            }
        }
        catch (Exception) { /* opisy są dodatkiem – wyszukiwanie działa bez nich */ }
        return result;
    }
}
