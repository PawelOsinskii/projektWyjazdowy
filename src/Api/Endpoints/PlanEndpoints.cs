using Microsoft.Extensions.Caching.Memory;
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

        // scope: travel (domyślnie – loty i noclegi) | all | day (z parametrem day); links=true – link do mapy przy każdym punkcie.
        trip.MapGet("/message", async (Guid tripId, string? scope, DateOnly? day, bool? links, Db db) =>
        {
            if (await db.LoadTrip(tripId) is not { } t) return Validation.NotFound("wyjazd");
            MessageScope? parsed = (scope ?? "travel") switch
            {
                "travel" => MessageScope.Travel, "all" => MessageScope.All, "day" => MessageScope.Day, _ => null,
            };
            if (parsed is null) return new Validation().Error("scope", "Nieznany zakres wiadomości.").Problem();
            if (parsed == MessageScope.Day && day is null) return new Validation().Error("day", "Wybierz dzień.").Problem();
            return Results.Ok(new MessageDto(TripPlan.Message(t, new MessageOptions(parsed.Value, day, links == true))));
        });

        // --- Loty ---

        trip.MapPost("/flights", async (Guid tripId, FlightInput n, Db db) =>
        {
            if (await db.LoadTrip(tripId) is not { } t) return Validation.NotFound("wyjazd");
            if (await db.Retried<Flight>(t, n.Id, t => t.Flights.Any(f => f.Id == n.Id)) is { } retried) return retried;
            var v = Validate(n);
            if (!v.IsValid) return v.Problem();
            var f = new Flight { Id = n.Id ?? Guid.NewGuid() };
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
            foreach (var p in t.Participants) { p.Flights.Remove(f); CheckIns.Prune(p); }
            t.Flights.Remove(f);
            await db.SaveChangesAsync();
            return Results.Ok(await db.Details(t));
        });

        // --- Hotele ---

        // Wszyscy uczestnicy na wszystkich lotach (wyjątki odznacza się potem przy uczestniku).
        trip.MapPost("/flights/assign-all", async (Guid tripId, Db db) =>
        {
            if (await db.LoadTrip(tripId) is not { } t) return Validation.NotFound("wyjazd");
            foreach (var p in t.Participants)
                foreach (var f in t.Flights.Where(f => !p.Flights.Contains(f))) p.Flights.Add(f);
            await db.SaveChangesAsync();
            return Results.Ok(await db.Details(t));
        });

        trip.MapPost("/hotels", async (Guid tripId, HotelInput n, Db db, INbpRates nbp, IMemoryCache cache, CancellationToken ct) =>
        {
            if (await db.LoadTrip(tripId) is not { } t) return Validation.NotFound("wyjazd");
            if (await db.Retried<Hotel>(t, n.Id, t => t.Hotels.Any(h => h.Id == n.Id)) is { } retried) return retried;
            var h = new Hotel { Id = n.Id ?? Guid.NewGuid() };
            var v = Validate(n, t, h);
            if (!v.IsValid) return v.Problem();
            Apply(h, n, t);
            t.Hotels.Add(h);
            if (await SaveHotelCost(t, h, nbp, cache, ct) is { } error) return error;
            await db.SaveChangesAsync();
            return Results.Ok(await db.Details(t));
        });

        trip.MapPut("/hotels/{hotelId:guid}", async (Guid tripId, Guid hotelId, HotelInput n, Db db, INbpRates nbp, IMemoryCache cache, CancellationToken ct) =>
        {
            if (await db.LoadTrip(tripId) is not { } t) return Validation.NotFound("wyjazd");
            if (t.Hotels.FirstOrDefault(x => x.Id == hotelId) is not { } h) return Validation.NotFound("hotel");
            var v = Validate(n, t, h);
            if (!v.IsValid) return v.Problem();
            Apply(h, n, t);
            if (await SaveHotelCost(t, h, nbp, cache, ct) is { } error) return error;
            await db.SaveChangesAsync();
            return Results.Ok(await db.Details(t));
        });

        trip.MapDelete("/hotels/{hotelId:guid}", async (Guid tripId, Guid hotelId, Db db) =>
        {
            if (await db.LoadTrip(tripId) is not { } t) return Validation.NotFound("wyjazd");
            if (t.Hotels.FirstOrDefault(x => x.Id == hotelId) is not { } h) return Validation.NotFound("hotel");
            if (Hotels.RemoveCost(t, h) is { } error) return new Validation().Error("price", error).Problem();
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
                return Results.Ok(found.Select(p => new PlaceDto(p.Name, p.Address, p.City, p.Latitude, p.Longitude,
                    TripPlan.MapsLink(new Hotel { Latitude = p.Latitude, Longitude = p.Longitude }))));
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

    /// <summary>Koszt hotelu w budżecie zgodny z ceną (kurs waluty pobierany jak przy koszcie).</summary>
    static async Task<IResult?> SaveHotelCost(Trip t, Hotel h, INbpRates nbp, IMemoryCache cache, CancellationToken ct)
    {
        if (Hotels.Total(h) is not null && await RateEndpoints.EnsureRate(t, h.Currency, nbp, cache, ct) is { } noRate) return noRate;
        return Hotels.SyncCost(t, h) is { } error ? new Validation().Error("price", error).Problem() : null;
    }

    static Validation Validate(HotelInput n, Trip t, Hotel h)
    {
        var v = new Validation().Required("name", n.Name, 200, "Nazwa hotelu");
        var currency = (n.Currency ?? h.Currency).Trim().ToUpperInvariant();
        if (!Currencies.IsKnown(currency)) v.Error("currency", "Wybierz walutę z listy.");
        if (n.Price is { } price && (price <= 0 || decimal.Round(price, 2) != price))
            v.Error("price", "Cena musi być większa od zera (najwyżej 2 miejsca po przecinku).");
        var rooms = n.Rooms ?? [];
        if (rooms.Length > 50) v.Error("rooms", "Najwyżej 50 pokoi.");
        foreach (var r in rooms)
        {
            if (string.IsNullOrWhiteSpace(r.Name)) v.Error("rooms", "Podaj nazwę każdego pokoju (np. Pokój 1).");
            else if (r.Name.Trim().Length > 100) v.Error("rooms", "Nazwa pokoju może mieć najwyżej 100 znaków.");
            if (r.Beds is < 1 or > 20) v.Error("rooms", "Pokój może mieć od 1 do 20 miejsc.");
            if (r.Description?.Trim().Length > 200) v.Error("rooms", "Opis pokoju może mieć najwyżej 200 znaków.");
            if (r.Price is { } p && (p < 0 || decimal.Round(p, 2) != p)) v.Error("rooms", "Cena pokoju nie może być ujemna (najwyżej 2 miejsca po przecinku).");
            if ((r.ParticipantIds ?? []).Any(id => t.Participants.All(x => x.Id != id))) v.Error("rooms", "Nie znaleziono uczestnika wyjazdu.");
        }
        if (Clean(n.Address).Length > 300) v.Error("address", "Adres może mieć najwyżej 300 znaków.");
        if (Clean(n.City).Length > 100) v.Error("city", "Najwyżej 100 znaków.");
        if (n.CheckOut < n.CheckIn) v.Error("checkOut", "Wymeldowanie nie może być przed zameldowaniem.");
        var url = Clean(n.MapsUrl);
        if (url.Length > 0 && (url.Length > 1000 || !Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https")))
            v.Error("mapsUrl", "Wklej pełny link zaczynający się od https://");
        if (n.Latitude.HasValue != n.Longitude.HasValue || n.Latitude is < -90 or > 90 || n.Longitude is < -180 or > 180)
            v.Error("latitude", "Niepoprawne współrzędne.");
        return v;
    }

    static void Apply(Hotel h, HotelInput n, Trip t)
    {
        h.Currency = (n.Currency ?? h.Currency).Trim().ToUpperInvariant();
        if (n.Rooms is not null)
        {
            var old = h.Rooms.ToDictionary(r => r.Id);
            h.Rooms = n.Rooms.Select((r, i) =>
            {
                var room = r.Id is { } id && old.TryGetValue(id, out var existing) ? existing : new Room { Id = r.Id ?? Guid.NewGuid() };
                room.Name = Clean(r.Name);
                room.Beds = r.Beds;
                room.Description = Clean(r.Description);
                room.Price = r.Price;
                room.SortOrder = i;
                room.Participants = t.Participants.Where(p => (r.ParticipantIds ?? []).Contains(p.Id)).ToList();
                return room;
            }).ToList();
        }
        // Przy pokojach cena to suma cen pokoi – ręcznej nie zapisujemy.
        h.Price = h.Rooms.Count > 0 ? null : n.Price;
        h.Name = Clean(n.Name);
        h.Address = Clean(n.Address);
        h.City = Clean(n.City);
        h.CheckIn = n.CheckIn;
        h.CheckOut = n.CheckOut;
        h.Latitude = n.Latitude;
        h.Longitude = n.Longitude;
        h.MapsUrl = Clean(n.MapsUrl) is { Length: > 0 } url ? url : null;
    }
}
