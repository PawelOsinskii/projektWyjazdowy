using Api.Data;
using Domain;

namespace Api.Endpoints;

/// <summary>Plan dzień po dniu: punkty planu i ich kolejność.</summary>
public static class ItineraryEndpoints
{
    public static void MapItineraryEndpoints(this IEndpointRouteBuilder app)
    {
        var plan = app.MapGroup("/api/trips/{tripId:guid}/plan");

        plan.MapPost("/", async (Guid tripId, PlanItemInput n, Db db) =>
        {
            if (await db.LoadTrip(tripId) is not { } t) return Validation.NotFound("wyjazd");
            if (await db.Retried<PlanItem>(t, n.Id, t => t.PlanItems.Any(i => i.Id == n.Id)) is { } retried) return retried;
            var (v, kind) = Validate(n);
            if (!v.IsValid) return v.Problem();
            var item = new PlanItem { Id = n.Id ?? Guid.NewGuid() };
            Apply(item, n, kind);
            t.PlanItems.Add(item);
            Itinerary.Place(t, item);
            await db.SaveChangesAsync();
            return Results.Ok(await db.Details(t));
        });

        plan.MapPut("/{itemId:guid}", async (Guid tripId, Guid itemId, PlanItemInput n, Db db) =>
        {
            if (await db.LoadTrip(tripId) is not { } t) return Validation.NotFound("wyjazd");
            if (t.PlanItems.FirstOrDefault(i => i.Id == itemId) is not { } item) return Validation.NotFound("punkt planu");
            var (v, kind) = Validate(n);
            if (!v.IsValid) return v.Problem();
            var moved = item.Date != n.Date || item.Time != n.Time;
            Apply(item, n, kind);
            // Zmiana dnia lub godziny ustawia punkt na nowo; sama zmiana opisu zostawia go na miejscu.
            if (moved) Itinerary.Place(t, item);
            await db.SaveChangesAsync();
            return Results.Ok(await db.Details(t));
        });

        plan.MapDelete("/{itemId:guid}", async (Guid tripId, Guid itemId, Db db) =>
        {
            if (await db.LoadTrip(tripId) is not { } t) return Validation.NotFound("wyjazd");
            if (t.PlanItems.FirstOrDefault(i => i.Id == itemId) is not { } item) return Validation.NotFound("punkt planu");
            t.PlanItems.Remove(item);
            await db.SaveChangesAsync();
            return Results.Ok(await db.Details(t));
        });

        plan.MapPost("/{itemId:guid}/move", async (Guid tripId, Guid itemId, MoveInput n, Db db) =>
        {
            if (await db.LoadTrip(tripId) is not { } t) return Validation.NotFound("wyjazd");
            if (t.PlanItems.FirstOrDefault(i => i.Id == itemId) is not { } item) return Validation.NotFound("punkt planu");
            // Na brzegu dnia nic się nie zmienia – to nie błąd (np. podwójne kliknięcie).
            if (Itinerary.Move(t, item, n.Delta)) await db.SaveChangesAsync();
            return Results.Ok(await db.Details(t));
        });
    }

    static (Validation, PlanItemKind) Validate(PlanItemInput n)
    {
        var v = new Validation().Required("title", n.Title, 200, "Nazwa");
        var kind = PlanItemKind.Other;
        if (n.Kind is not null && (!Enum.TryParse(n.Kind, ignoreCase: true, out kind) || int.TryParse(n.Kind, out _)))
            v.Error("kind", "Nieznany rodzaj punktu.");
        if (n.Description?.Length > 4000) v.Error("description", "Opis może mieć najwyżej 4000 znaków.");
        if (n.DurationMinutes is < 1 or > 24 * 60) v.Error("durationMinutes", "Czas trwania: od 1 minuty do 24 godzin.");
        if (n.PlaceName?.Trim().Length > 200) v.Error("placeName", "Najwyżej 200 znaków.");
        if (n.Address?.Trim().Length > 300) v.Error("address", "Najwyżej 300 znaków.");
        if (n.Latitude.HasValue != n.Longitude.HasValue || n.Latitude is < -90 or > 90 || n.Longitude is < -180 or > 180)
            v.Error("latitude", "Niepoprawne współrzędne.");
        var link = n.Link?.Trim() ?? "";
        if (link.Length > 0 && (link.Length > 1000 || !Uri.TryCreate(link, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https")))
            v.Error("link", "Wklej pełny link zaczynający się od https://");
        return (v, n.Kind is null ? PlanItemKind.Sightseeing : kind);
    }

    static void Apply(PlanItem i, PlanItemInput n, PlanItemKind kind)
    {
        i.Date = n.Date;
        i.Time = n.Time;
        i.Title = n.Title!.Trim();
        i.Description = n.Description?.Trim() ?? "";
        i.Kind = kind;
        i.DurationMinutes = n.DurationMinutes;
        i.PlaceName = n.PlaceName?.Trim() ?? "";
        i.Address = n.Address?.Trim() ?? "";
        i.Latitude = n.Latitude;
        i.Longitude = n.Longitude;
        i.Link = string.IsNullOrWhiteSpace(n.Link) ? null : n.Link.Trim();
    }
}
