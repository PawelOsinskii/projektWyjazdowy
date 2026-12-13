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

        nearby.MapPost("/", async (Guid tripId, NearbyInput n, Db db, IPlaceSearch places, IMemoryCache cache, CancellationToken ct) =>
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

            return Results.Ok(Nearby.Results(t, lat, lon, km, kinds, found).Select(r => new NearbyResultDto(
                r.Place.Name, r.Place.Address, r.Place.Latitude, r.Place.Longitude, Key(r.Kind), Nearby.Label(r.Kind),
                TripDetails.CamelName(Nearby.PlanKind(r.Kind)), Math.Round(r.DistanceKm, 2), Nearby.DistanceText(r.DistanceKm), r.InPlan,
                r.Place.Website, r.Place.OpeningHours,
                TripPlan.MapsLink(new Hotel { Latitude = r.Place.Latitude, Longitude = r.Place.Longitude }))));
        });
    }
}
