using System.Net;
using System.Net.Http.Json;
using Api.Endpoints;
using Api.External;
using Xunit;

namespace Tests.Api;

[Collection("api")]
public class PlanApiTests(ApiFactory api)
{
    readonly HttpClient c = api.CreateClient();
    static readonly DateOnly Day = new(2027, 2, 12);

    static FlightInput Flight(string number = "lo  351", string from = "WAW", string to = "SZG", DateOnly? arrival = null) =>
        new(number, "LOT", from, "Miasto " + from, to, "Miasto " + to, Day, new(9, 40), arrival, new(11, 25));

    Task<TripDetails> AddFlight(Guid tripId, FlightInput f) => c.PostAsJsonAsync($"/api/trips/{tripId}/flights", f).Ok<TripDetails>();

    // --- Loty ---

    [Fact]
    public async Task Add_flight_normalizes_number_and_returns_texts_and_link()
    {
        var t = await c.CreateTrip();
        var f = (await AddFlight(t.Id, Flight())).Flights.Single();
        Assert.Equal("LO 351", f.Number);
        Assert.Equal("12.02 (pt) 09:40–11:25", f.TimeText);
        Assert.Equal("Miasto WAW (WAW) → Miasto SZG (SZG)", f.RouteText);
        Assert.Equal("https://www.flightradar24.com/data/flights/lo351", f.Link);
    }

    [Fact]
    public async Task Flight_validation()
    {
        var t = await c.CreateTrip();
        var url = $"/api/trips/{t.Id}/flights";
        await c.PostAsJsonAsync(url, Flight(number: " ")).Invalid("number");
        await c.PostAsJsonAsync(url, Flight() with { FromCode = "", FromCity = "" }).Invalid("fromCity");
        await c.PostAsJsonAsync(url, Flight() with { ToCode = "WARSZAWA" }).Invalid("toCode");
        await c.PostAsJsonAsync(url, Flight() with { DepartureDate = null }).Invalid("departureDate");
        Assert.Equal("Przylot nie może być przed wylotem.",
            await c.PostAsJsonAsync(url, Flight(arrival: Day.AddDays(-1))).Invalid("arrivalDate"));
    }

    [Fact]
    public async Task Edit_and_delete_flight()
    {
        var t = await c.CreateTrip();
        var id = (await AddFlight(t.Id, Flight())).Flights.Single().Id;
        var d = await c.PutAsJsonAsync($"/api/trips/{t.Id}/flights/{id}", Flight("FR 1234", "KRK", "BGY")).Ok<TripDetails>();
        Assert.Equal(("FR 1234", "KRK", "BGY"), (d.Flights.Single().Number, d.Flights.Single().FromCode, d.Flights.Single().ToCode));
        d = await c.DeleteAsync($"/api/trips/{t.Id}/flights/{id}").Ok<TripDetails>();
        Assert.Empty(d.Flights);
        await c.DeleteAsync($"/api/trips/{t.Id}/flights/{id}").Fails(HttpStatusCode.NotFound);
    }

    // --- Uczestnicy na lotach ---

    [Fact]
    public async Task Participants_are_pinned_to_flights_and_listed_as_passengers()
    {
        var t = await c.CreateTrip();
        var d = await AddFlight(t.Id, Flight("LO 351", "WAW", "SZG"));
        d = await AddFlight(t.Id, Flight("LO 3904", "GDN", "WAW") with { DepartureTime = new(6, 10), ArrivalTime = new(7, 5) });
        var waw = d.Flights.Single(f => f.Number == "LO 351").Id;
        var gdn = d.Flights.Single(f => f.Number == "LO 3904").Id;

        await c.PostAsJsonAsync($"/api/trips/{t.Id}/participants", new ParticipantInput("Paweł", null, [waw])).Ok<TripDetails>();
        d = await c.PostAsJsonAsync($"/api/trips/{t.Id}/participants", new ParticipantInput("Piotr", null, [gdn, waw])).Ok<TripDetails>();

        Assert.Equal(["LO 3904", "LO 351"], d.Flights.Select(f => f.Number)); // po godzinie wylotu
        Assert.Equal(["Piotr"], d.Flights.Single(f => f.Id == gdn).Passengers);
        Assert.Equal(["Paweł", "Piotr"], d.Flights.Single(f => f.Id == waw).Passengers);
        Assert.Equal([gdn, waw], d.Participants.Single(p => p.FullName == "Piotr").FlightIds);
    }

    [Fact]
    public async Task Editing_participant_changes_flights_and_null_keeps_them()
    {
        var t = await c.CreateTrip();
        var d = await AddFlight(t.Id, Flight("LO 351"));
        d = await AddFlight(t.Id, Flight("FR 1234"));
        var (a, b) = (d.Flights.First().Id, d.Flights.Last().Id);
        var pid = (await c.PostAsJsonAsync($"/api/trips/{t.Id}/participants", new ParticipantInput("Jan", null, [a])).Ok<TripDetails>())
            .Participants.Single().Id;

        d = await c.PutAsJsonAsync($"/api/trips/{t.Id}/participants/{pid}", new ParticipantInput("Jan", null, [b])).Ok<TripDetails>();
        Assert.Equal([b], d.Participants.Single().FlightIds);

        d = await c.PutAsJsonAsync($"/api/trips/{t.Id}/participants/{pid}", new ParticipantInput("Jan K.", 100)).Ok<TripDetails>();
        Assert.Equal([b], d.Participants.Single().FlightIds);

        d = await c.PutAsJsonAsync($"/api/trips/{t.Id}/participants/{pid}", new ParticipantInput("Jan K.", 100, [])).Ok<TripDetails>();
        Assert.Empty(d.Participants.Single().FlightIds);
    }

    [Fact]
    public async Task Flight_from_another_trip_is_rejected()
    {
        var other = await c.CreateTrip();
        var foreign = (await AddFlight(other.Id, Flight())).Flights.Single().Id;
        var t = await c.CreateTrip();
        Assert.Equal("Wybrany lot nie należy do tego wyjazdu.",
            await c.PostAsJsonAsync($"/api/trips/{t.Id}/participants", new ParticipantInput("Jan", null, [foreign])).Invalid("flightIds"));
    }

    [Fact]
    public async Task Deleting_flight_unpins_participants()
    {
        var t = await c.CreateTrip();
        var fid = (await AddFlight(t.Id, Flight())).Flights.Single().Id;
        await c.PostAsJsonAsync($"/api/trips/{t.Id}/participants", new ParticipantInput("Jan", null, [fid])).Ok<TripDetails>();
        var d = await c.DeleteAsync($"/api/trips/{t.Id}/flights/{fid}").Ok<TripDetails>();
        Assert.Empty(d.Participants.Single().FlightIds);
    }

    // --- Hotele ---

    [Fact]
    public async Task Add_edit_delete_hotel()
    {
        var t = await c.CreateTrip();
        var input = new HotelInput("Hotel Alpenhof", "Dorfstraße 1", "Zell am See", Day, Day.AddDays(7), FakePlaceSearch.PlaceId, null);
        var h = (await c.PostAsJsonAsync($"/api/trips/{t.Id}/hotels", input).Ok<TripDetails>()).Hotels.Single();
        Assert.Equal("Dorfstraße 1, Zell am See", h.FullAddress);
        Assert.Contains("query_place_id=" + FakePlaceSearch.PlaceId, h.MapsLink);
        Assert.Equal($"/api/places/{FakePlaceSearch.PlaceId}/photo", h.PhotoUrl);

        var d = await c.PutAsJsonAsync($"/api/trips/{t.Id}/hotels/{h.Id}",
            input with { MapsUrl = "https://maps.app.goo.gl/abc", GooglePlaceId = null }).Ok<TripDetails>();
        Assert.Equal("https://maps.app.goo.gl/abc", d.Hotels.Single().MapsLink);
        Assert.Null(d.Hotels.Single().PhotoUrl);

        d = await c.DeleteAsync($"/api/trips/{t.Id}/hotels/{h.Id}").Ok<TripDetails>();
        Assert.Empty(d.Hotels);
    }

    [Fact]
    public async Task Hotel_validation()
    {
        var t = await c.CreateTrip();
        var url = $"/api/trips/{t.Id}/hotels";
        var ok = new HotelInput("Hotel", "", "", null, null, null, null);
        await c.PostAsJsonAsync(url, ok with { Name = "" }).Invalid("name");
        await c.PostAsJsonAsync(url, ok with { CheckIn = Day, CheckOut = Day.AddDays(-1) }).Invalid("checkOut");
        await c.PostAsJsonAsync(url, ok with { MapsUrl = "javascript:alert(1)" }).Invalid("mapsUrl");
        await c.PostAsJsonAsync(url, ok with { GooglePlaceId = "../../etc" }).Invalid("googlePlaceId");
    }

    // --- Wiadomość ---

    [Fact]
    public async Task Message_contains_flights_with_passengers_and_price_but_no_costs()
    {
        var t = await c.CreateTrip(price: 1500, name: "Narty");
        await c.AddCost(t.Id, 98765);
        var fid = (await AddFlight(t.Id, Flight("LO 351"))).Flights.Single().Id;
        await c.PostAsJsonAsync($"/api/trips/{t.Id}/participants", new ParticipantInput("Piotr Nowak", 1234, [fid])).Ok<TripDetails>();

        var m = (await c.GetAsync($"/api/trips/{t.Id}/message").Ok<MessageDto>()).Text;
        Assert.StartsWith("*Narty*", m);
        Assert.Contains("LO 351", m);
        Assert.Contains("Lecą: Piotr Nowak", m);
        Assert.Contains("Cena od osoby", m);
        Assert.DoesNotContain("98", m);
        Assert.DoesNotContain("1234", m);
    }

    // --- Pobieranie lotu ---

    [Fact]
    public async Task Lookup_returns_flight_data()
    {
        var found = await c.PostAsJsonAsync("/api/flights/lookup", new FlightLookupInput("lo351", Day)).Ok<List<FlightInfo>>();
        var f = found.Single();
        Assert.Equal(("LO 351", "LOT", "WAW", "SZG", Day), (f.Number, f.Airline, f.FromCode, f.ToCode, f.DepartureDate));
        Assert.Equal(new TimeOnly(9, 40), f.DepartureTime);
    }

    [Fact]
    public async Task Lookup_errors()
    {
        Assert.Contains("Nie znaleziono lotu XY 999",
            await c.PostAsJsonAsync("/api/flights/lookup", new FlightLookupInput("XY 999", Day)).Fails(HttpStatusCode.NotFound));
        await c.PostAsJsonAsync("/api/flights/lookup", new FlightLookupInput("XX500", Day)).Fails(HttpStatusCode.BadGateway);
        await c.PostAsJsonAsync("/api/flights/lookup", new FlightLookupInput("XX503", Day)).Fails(HttpStatusCode.ServiceUnavailable);
        await c.PostAsJsonAsync("/api/flights/lookup", new FlightLookupInput("to nie lot", Day)).Invalid("number");
        await c.PostAsJsonAsync("/api/flights/lookup", new FlightLookupInput("LO351", null)).Invalid("date");
    }

    // --- Wyszukiwanie hotelu ---

    [Fact]
    public async Task Place_search_and_photo()
    {
        var found = await c.PostAsJsonAsync("/api/places/search", new PlaceSearchInput("Hotel Alpenhof Zell am See")).Ok<List<PlaceDto>>();
        var p = found.Single();
        Assert.Equal(("Hotel Alpenhof", "Zell am See"), (p.Name, p.City));
        var photo = await c.GetAsync(p.PhotoUrl);
        Assert.Equal("image/jpeg", photo.Content.Headers.ContentType?.MediaType);
        Assert.Equal(FakePlaceSearch.Jpeg, await photo.Content.ReadAsByteArrayAsync());
        Assert.Contains("private", photo.Headers.CacheControl?.ToString());
    }

    [Fact]
    public async Task Place_search_empty_and_invalid()
    {
        Assert.Empty(await c.PostAsJsonAsync("/api/places/search", new PlaceSearchInput("brak")).Ok<List<PlaceDto>>());
        await c.PostAsJsonAsync("/api/places/search", new PlaceSearchInput(" ")).Invalid("query");
        await c.GetAsync("/api/places/ChIJ_nieznane_000/photo").Fails(HttpStatusCode.NotFound);
    }
}
