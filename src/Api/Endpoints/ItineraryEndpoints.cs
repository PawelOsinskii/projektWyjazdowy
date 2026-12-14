using Microsoft.EntityFrameworkCore;
using Api.Data;
using Api.External;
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

        // --- Plan od Claude: prompt do skopiowania, podgląd i import odpowiedzi ---

        plan.MapPost("/prompt", async (Guid tripId, PlanPromptInput n, Db db) =>
        {
            if (await db.LoadTrip(tripId) is not { } t) return Validation.NotFound("wyjazd");
            if (n.Wishes?.Length > 2000) return new Validation().Error("wishes", "Najwyżej 2000 znaków.").Problem();
            return Results.Ok(new MessageDto(PlanImport.Prompt(t, n.Wishes)));
        });

        // Import lotów, uczestników, hoteli i kosztów: prompt (bez imion i kwot) i podgląd dopasowany do wyjazdu i bazy osób.
        app.MapPost("/api/trips/{tripId:guid}/import/prompt", async (Guid tripId, Db db) =>
            await db.LoadTrip(tripId) is { } t ? Results.Ok(new MessageDto(TripImport.Prompt(t))) : Validation.NotFound("wyjazd"));

        app.MapPost("/api/trips/{tripId:guid}/import/preview", async (Guid tripId, TripImportInput n, Db db) =>
        {
            if (await db.LoadTrip(tripId) is not { } t) return Validation.NotFound("wyjazd");
            if (ImportText(new PlanImportInput(n.Text)) is { } bad) return bad;
            var people = await db.People.AsNoTracking().ToListAsync();
            var categories = await db.CostCategories.AsNoTracking().ToListAsync();
            return Results.Ok(TripImportDto.From(TripImport.Parse(t, people, categories, n.Text)));
        });

        plan.MapPost("/import/preview", async (Guid tripId, PlanImportInput n, Db db) =>
        {
            if (await db.LoadTrip(tripId) is not { } t) return Validation.NotFound("wyjazd");
            if (ImportText(n) is { } bad) return bad;
            var r = PlanImport.Parse(t, n.Text);
            return Results.Ok(new ImportPreviewDto(r.Items.Select(ImportedItemDto.From), r.Warnings));
        });

        plan.MapPost("/import", async (Guid tripId, PlanImportInput n, Db db, IPlaceSearch places, CancellationToken ct) =>
        {
            if (await db.LoadTrip(tripId) is not { } t) return Validation.NotFound("wyjazd");
            if (ImportText(n) is { } bad) return bad;
            var r = PlanImport.Parse(t, n.Text);
            if (r.Items.Count == 0) return new Validation().Error("text", r.Warnings.FirstOrDefault() ?? "Brak punktów.").Problem();

            var warnings = new List<string>(r.Warnings);
            var pins = n.Pins ? await FindPins(t, r.Items, places, warnings, ct) : [];
            // Odniesienie dla wiarygodności pinezek liczy się przed usunięciem starego planu.
            PlanImport.Apply(t, r.Items, n.Replace, pins);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new ImportDoneDto(await db.Details(t), r.Items.Count, pins.Count(p => p is not null), warnings));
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

    static IResult? ImportText(PlanImportInput n) =>
        string.IsNullOrWhiteSpace(n.Text) ? new Validation().Error("text", "Wklej odpowiedź Claude.").Problem()
        : n.Text.Length > 200_000 ? new Validation().Error("text", "Tekst jest za długi.").Problem()
        : null;

    const int MaxPinSearches = 60;

    /// <summary>
    /// Pinezki z wyszukiwarki (Geoapify) dla punktów z miejscem lub adresem: po jednym zapytaniu na różny tekst,
    /// najwyżej 4 naraz; wynik daleko od wyjazdu jest odrzucany. Błąd usługi (np. limit) – reszta bez pinezek, z uwagą.
    /// </summary>
    static async Task<List<(double Lat, double Lon)?>> FindPins(Trip t, IReadOnlyList<ImportedItem> items, IPlaceSearch places,
        List<string> warnings, CancellationToken ct)
    {
        var queries = items.Select(i => PlanImport.PinQuery(t, i)).ToList();
        var distinct = queries.OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxPinSearches).ToList();
        var found = new System.Collections.Concurrent.ConcurrentDictionary<string, (double, double)?>(StringComparer.OrdinalIgnoreCase);
        using var gate = new SemaphoreSlim(4);
        string? failure = null;
        await Task.WhenAll(distinct.Select(async q =>
        {
            await gate.WaitAsync(ct);
            try
            {
                if (failure is not null) return;
                var results = await places.Search(q, ct);
                found[q] = results.FirstOrDefault(p => PlanImport.PlausiblePin(t, p.Latitude, p.Longitude)) is { } hit
                    ? (hit.Latitude, hit.Longitude) : null;
            }
            catch (ExternalServiceException e) { failure ??= e.Message; }
            finally { gate.Release(); }
        }));
        if (failure is not null) warnings.Add($"Nie wszystkie pinezki ustawiono: {failure}");
        var missing = queries.Count(q => q is not null && found.GetValueOrDefault(q) is null);
        if (missing > 0) warnings.Add($"Bez pinezki: {missing} – ustaw je w edycji punktu (Szukaj).");
        return queries.Select(q => q is not null ? found.GetValueOrDefault(q) : null).ToList();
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
