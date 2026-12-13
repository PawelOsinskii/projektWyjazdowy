using System.Text.RegularExpressions;
using Api.Data;
using Api.External;
using Domain;

namespace Api.Endpoints;

/// <summary>Plan wyjazdu: loty, hotele, pobieranie danych z usług zewnętrznych i tekst na WhatsAppa.</summary>
public static partial class PlanEndpoints
{
    [GeneratedRegex(@"^[A-Z0-9]{2}\d{1,4}[A-Z]?$")]
    private static partial Regex FlightNumber();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    public static void MapPlanEndpoints(this IEndpointRouteBuilder app)
    {
        var trip = app.MapGroup("/api/trips/{tripId:guid}");

        trip.MapGet("/message", async (Guid tripId, Db db) =>
            await db.LoadTrip(tripId) is { } t ? Results.Ok(new MessageDto(TripPlan.Message(t))) : Validation.NotFound("wyjazd"));

        // --- Loty ---

        trip.MapPost("/flights", async (Guid tripId, FlightInput n, Db db) =>
        {
            if (await db.LoadTrip(tripId) is not { } t) return Validation.NotFound("wyjazd");
            var v = Validate(n);
            if (!v.IsValid) return v.Problem();
            var f = new Flight();
            Apply(f, n);
            t.Flights.Add(f);
            await db.SaveChangesAsync();
            return Results.Ok(await db.Details(t));
        });

        trip.MapPut("/flights/{flightId:guid}", async (Guid tripId, Guid flightId, FlightInput n, Db db) =>
        {
            if (await db.LoadTrip(tripId) is not { } t) return Validation.NotFound("wyjazd");
            if (t.Flights.FirstOrDefault(x => x.Id == flightId) is not { } f) return Validation.NotFound("lot");
            var v = Validate(n);
            if (!v.IsValid) return v.Problem();
            Apply(f, n);
            await db.SaveChangesAsync();
            return Results.Ok(await db.Details(t));
        });

        trip.MapDelete("/flights/{flightId:guid}", async (Guid tripId, Guid flightId, Db db) =>
        {
            if (await db.LoadTrip(tripId) is not { } t) return Validation.NotFound("wyjazd");
            if (t.Flights.FirstOrDefault(x => x.Id == flightId) is not { } f) return Validation.NotFound("lot");
            foreach (var p in t.Participants) p.Flights.Remove(f);
            t.Flights.Remove(f);
            await db.SaveChangesAsync();
            return Results.Ok(await db.Details(t));
        });

        // --- Hotele ---

        trip.MapPost("/hotels", async (Guid tripId, HotelInput n, Db db) =>
        {
            if (await db.LoadTrip(tripId) is not { } t) return Validation.NotFound("wyjazd");
            var v = Validate(n);
            if (!v.IsValid) return v.Problem();
            var h = new Hotel();
            Apply(h, n);
            t.Hotels.Add(h);
            await db.SaveChangesAsync();
            return Results.Ok(await db.Details(t));
        });

        trip.MapPut("/hotels/{hotelId:guid}", async (Guid tripId, Guid hotelId, HotelInput n, Db db) =>
        {
            if (await db.LoadTrip(tripId) is not { } t) return Validation.NotFound("wyjazd");
            if (t.Hotels.FirstOrDefault(x => x.Id == hotelId) is not { } h) return Validation.NotFound("hotel");
            var v = Validate(n);
            if (!v.IsValid) return v.Problem();
            Apply(h, n);
            await db.SaveChangesAsync();
            return Results.Ok(await db.Details(t));
        });

        trip.MapDelete("/hotels/{hotelId:guid}", async (Guid tripId, Guid hotelId, Db db) =>
        {
            if (await db.LoadTrip(tripId) is not { } t) return Validation.NotFound("wyjazd");
            if (t.Hotels.FirstOrDefault(x => x.Id == hotelId) is not { } h) return Validation.NotFound("hotel");
            t.Hotels.Remove(h);
            await db.SaveChangesAsync();
            return Results.Ok(await db.Details(t));
        });

        // --- Usługi zewnętrzne ---

        app.MapPost("/api/flights/lookup", async (FlightLookupInput n, IFlightLookup lookup, CancellationToken ct) =>
        {
            var number = NormalizeNumber(n.Number);
            var v = new Validation();
            if (number.Length == 0) v.Error("number", "Podaj numer lotu.");
            else if (!FlightNumber().IsMatch(number.Replace(" ", ""))) v.Error("number", "Numer lotu wygląda na niepoprawny (np. LO 351, FR1234).");
            if (n.Date is null) v.Error("date", "Podaj datę wylotu.");
            if (!v.IsValid) return v.Problem();
            try
            {
                var found = await lookup.Find(number, n.Date!.Value, ct);
                return found.Count > 0
                    ? Results.Ok(found)
                    : Results.Problem(statusCode: 404,
                        title: $"Nie znaleziono lotu {number} w dniu {n.Date:dd.MM.yyyy}. Sprawdź numer i datę albo wpisz lot ręcznie.");
            }
            catch (ExternalServiceException e) { return e.ToProblem(); }
        });

        app.MapPost("/api/places/search", async (PlaceSearchInput n, IPlaceSearch places, CancellationToken ct) =>
        {
            var v = new Validation().Required("query", n.Query, 300, "Nazwa lub adres hotelu");
            if (!v.IsValid) return v.Problem();
            try
            {
                var found = await places.Search(n.Query!.Trim(), ct);
                return Results.Ok(found.Select(p => new PlaceDto(p.PlaceId, p.Name, p.Address, p.City, p.MapsUrl,
                    p.HasPhoto ? $"/api/places/{p.PlaceId}/photo" : null)));
            }
            catch (ExternalServiceException e) { return e.ToProblem(); }
        });

        app.MapGet("/api/places/{placeId}/photo", async (string placeId, IPlaceSearch places, HttpContext http, CancellationToken ct) =>
        {
            if (!PlaceIds.Pattern().IsMatch(placeId)) return Validation.NotFound("zdjęcie");
            try
            {
                if (await places.Photo(placeId, ct) is not { } photo) return Validation.NotFound("zdjęcie");
                // Zdjęcie tylko w pamięci przeglądarki (nie zapisujemy go na serwerze – regulamin Google).
                http.Response.Headers.CacheControl = "private, max-age=86400";
                return Results.File(photo.Bytes, photo.ContentType);
            }
            catch (ExternalServiceException e) { return e.ToProblem(); }
        });
    }

    static string NormalizeNumber(string? number) => Spaces().Replace(number?.Trim().ToUpperInvariant() ?? "", " ");

    static string Clean(string? s) => s?.Trim() ?? "";

    static Validation Validate(FlightInput n)
    {
        var v = new Validation().Required("number", NormalizeNumber(n.Number), 20, "Numer lotu");
        if (Clean(n.FromCode).Length == 0 && Clean(n.FromCity).Length == 0) v.Error("fromCity", "Podaj miasto lub lotnisko wylotu.");
        if (Clean(n.ToCode).Length == 0 && Clean(n.ToCity).Length == 0) v.Error("toCity", "Podaj miasto lub lotnisko przylotu.");
        foreach (var (field, value) in new[] { ("fromCode", n.FromCode), ("toCode", n.ToCode) })
            if (Clean(value).Length > 4) v.Error(field, "Kod lotniska ma 3 litery (np. WAW).");
        foreach (var (field, value) in new[] { ("fromCity", n.FromCity), ("toCity", n.ToCity), ("airline", n.Airline) })
            if (Clean(value).Length > 100) v.Error(field, "Najwyżej 100 znaków.");
        if (n.DepartureDate is null) v.Error("departureDate", "Podaj datę wylotu.");
        if (n.ArrivalDate < n.DepartureDate) v.Error("arrivalDate", "Przylot nie może być przed wylotem.");
        return v;
    }

    static void Apply(Flight f, FlightInput n)
    {
        f.Number = NormalizeNumber(n.Number);
        f.Airline = Clean(n.Airline);
        f.FromCode = Clean(n.FromCode).ToUpperInvariant();
        f.FromCity = Clean(n.FromCity);
        f.ToCode = Clean(n.ToCode).ToUpperInvariant();
        f.ToCity = Clean(n.ToCity);
        f.DepartureDate = n.DepartureDate!.Value;
        f.DepartureTime = n.DepartureTime;
        f.ArrivalDate = n.ArrivalDate == n.DepartureDate ? null : n.ArrivalDate;
        f.ArrivalTime = n.ArrivalTime;
    }

    static Validation Validate(HotelInput n)
    {
        var v = new Validation().Required("name", n.Name, 200, "Nazwa hotelu");
        if (Clean(n.Address).Length > 300) v.Error("address", "Adres może mieć najwyżej 300 znaków.");
        if (Clean(n.City).Length > 100) v.Error("city", "Najwyżej 100 znaków.");
        if (n.CheckOut < n.CheckIn) v.Error("checkOut", "Wymeldowanie nie może być przed zameldowaniem.");
        var url = Clean(n.MapsUrl);
        if (url.Length > 0 && (url.Length > 1000 || !Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https")))
            v.Error("mapsUrl", "Wklej pełny link zaczynający się od https://");
        if (Clean(n.GooglePlaceId) is { Length: > 0 } id && !PlaceIds.Pattern().IsMatch(id))
            v.Error("googlePlaceId", "Niepoprawny identyfikator miejsca Google.");
        return v;
    }

    static void Apply(Hotel h, HotelInput n)
    {
        h.Name = Clean(n.Name);
        h.Address = Clean(n.Address);
        h.City = Clean(n.City);
        h.CheckIn = n.CheckIn;
        h.CheckOut = n.CheckOut;
        h.GooglePlaceId = Clean(n.GooglePlaceId) is { Length: > 0 } id ? id : null;
        h.MapsUrl = Clean(n.MapsUrl) is { Length: > 0 } url ? url : null;
    }
}
