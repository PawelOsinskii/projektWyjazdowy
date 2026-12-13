using System.Net.Http.Json;
using Api.Endpoints;
using Xunit;

namespace Tests.Api;

/// <summary>Numer rezerwacji lotu, „o której na lotnisku” i przesiadki, ubezpieczenie wyjazdu i uczestnika.</summary>
[Collection("api")]
public class TravelInfoApiTests(ApiFactory api)
{
    readonly HttpClient c = api.CreateClient();
    static readonly DateOnly Day = new(2027, 9, 22);

    static FlightInput Flight(string number, string from, string to, string dep, string arr) =>
        new(number, "", from, "", to, "", Day, TimeOnly.Parse(dep), null, TimeOnly.Parse(arr));

    [Fact]
    public async Task Airport_notes_per_passenger()
    {
        var t = await c.CreateTrip();
        await c.PostAsJsonAsync($"/api/trips/{t.Id}/flights", Flight("LO 3904", "GDN", "WAW", "06:10", "07:05")).Ok<TripDetails>();
        var d = await c.PostAsJsonAsync($"/api/trips/{t.Id}/flights", Flight("LO 351", "WAW", "SZG", "09:40", "11:25")).Ok<TripDetails>();
        var gdn = d.Flights.First().Id;
        var waw = d.Flights.Last().Id;

        await c.PostAsJsonAsync($"/api/trips/{t.Id}/participants", new ParticipantInput("Piotr", null, [gdn, waw])).Ok<TripDetails>();
        d = await c.PostAsJsonAsync($"/api/trips/{t.Id}/participants", new ParticipantInput("Paweł", null, [waw])).Ok<TripDetails>();

        var notes = d.Flights.Last().Airport.ToList();
        Assert.Equal(2, notes.Count);
        Assert.Equal(("Na lotnisku najpóźniej o 08:10", false, (TimeOnly?)new TimeOnly(8, 10)), (notes[0].Text, notes[0].IsConnection, notes[0].BeAt));
        Assert.Equal(["Paweł"], notes[0].Names);
        Assert.Equal(("Przesiadka: WAW, 2 h 35 min", true), (notes[1].Text, notes[1].IsConnection));
        Assert.Equal(["Piotr"], notes[1].Names);
        Assert.Empty(d.Flights.First().Airport.Single().Names);           // dolot – jedna informacja dla wszystkich

        var msg = (await c.GetFromJsonAsync<MessageDto>($"/api/trips/{t.Id}/message"))!.Text;
        Assert.Contains("⏰ Na lotnisku najpóźniej o 04:40", msg);
    }

    [Fact]
    public async Task Insurance_of_trip_and_participant()
    {
        var t = await c.CreateTrip();
        var d = await c.PutAsJsonAsync($"/api/trips/{t.Id}/insurance", new InsuranceInput(" Warta ", "PL-123", "+48 22 000 00 00")).Ok<TripDetails>();
        Assert.Equal(new InsuranceDto("Warta", "PL-123", "+48 22 000 00 00"), d.Insurance);

        // Zapis ustawień wyjazdu nie czyści polisy.
        d = await c.PutAsJsonAsync($"/api/trips/{t.Id}", new TripInput("Nowa", true, 8, 2)).Ok<TripDetails>();
        Assert.Equal("PL-123", d.Insurance.Policy);
        var msg = (await c.GetFromJsonAsync<MessageDto>($"/api/trips/{t.Id}/message"))!.Text;
        Assert.Contains("🛡️ *Ubezpieczenie*", msg);
        Assert.Contains("Telefon alarmowy: +48 22 000 00 00", msg);

        d = await c.PostAsJsonAsync($"/api/trips/{t.Id}/participants", new ParticipantInput("Mariusz", null, InsurancePolicy: " AXA-9 ")).Ok<TripDetails>();
        Assert.Equal("AXA-9", d.Participants.Single().InsurancePolicy);

        await c.PutAsJsonAsync($"/api/trips/{t.Id}/insurance", new InsuranceInput(new string('x', 101), null, null)).Invalid("company");
        d = await c.PutAsJsonAsync($"/api/trips/{t.Id}/insurance", new InsuranceInput(null, null, null)).Ok<TripDetails>();
        Assert.Equal(new InsuranceDto("", "", ""), d.Insurance);
    }

    [Fact]
    public async Task Bookings_with_people_and_flights()
    {
        var t = await c.CreateTrip();
        await c.PostAsJsonAsync($"/api/trips/{t.Id}/flights", Flight("LO 481", "WAW", "OSL", "07:55", "09:55")).Ok<TripDetails>();
        var d = await c.PostAsJsonAsync($"/api/trips/{t.Id}/flights", Flight("RC 435", "OSL", "FAE", "11:15", "12:05")).Ok<TripDetails>();
        var flights = d.Flights.Select(f => f.Id).ToArray();
        Guid Add(TripDetails x, string name) => x.Participants.Single(p => p.FullName == name).Id;
        d = await c.PostAsJsonAsync($"/api/trips/{t.Id}/participants", new ParticipantInput("Mariusz", null, flights)).Ok<TripDetails>();
        d = await c.PostAsJsonAsync($"/api/trips/{t.Id}/participants", new ParticipantInput("Krzysiek", null, flights)).Ok<TripDetails>();
        d = await c.PostAsJsonAsync($"/api/trips/{t.Id}/participants", new ParticipantInput("Mati", null, flights)).Ok<TripDetails>();
        var (mariusz, krzysiek, mati) = (Add(d, "Mariusz"), Add(d, "Krzysiek"), Add(d, "Mati"));

        var id = Guid.NewGuid();
        var input = new BookingInput(" xnd qfy ", "bagaż 20 kg", [mariusz, krzysiek], flights, id);
        d = await c.PostAsJsonAsync($"/api/trips/{t.Id}/bookings", input).Ok<TripDetails>();
        d = await c.PostAsJsonAsync($"/api/trips/{t.Id}/bookings", input).Ok<TripDetails>();       // powtórzenie z kolejki
        var b = Assert.Single(d.Bookings);
        Assert.Equal(("XNDQFY", "bagaż 20 kg"), (b.Code, b.Note));
        Assert.Equal(["Krzysiek", "Mariusz"], b.People);
        Assert.Equal(["Mati"], d.Flights.First().WithoutBooking);
        Assert.Equal(["XNDQFY"], d.Participants.Single(p => p.FullName == "Mariusz").BookingCodes);

        await c.PostAsJsonAsync($"/api/trips/{t.Id}/bookings", new BookingInput("XNDQFY", null, [mati], null)).Invalid("code");
        d = await c.PostAsJsonAsync($"/api/trips/{t.Id}/bookings", new BookingInput("XNAGMI", null, [mati], null)).Ok<TripDetails>();
        Assert.Empty(d.Flights.First().WithoutBooking);
        Assert.Equal([("XNAGMI", 1), ("XNDQFY", 2)], d.Flights.First().Bookings.Select(x => (x.Code, x.People)));

        // Numery rezerwacji nie trafiają na WhatsAppa.
        Assert.DoesNotContain("XNDQFY", (await c.GetFromJsonAsync<MessageDto>($"/api/trips/{t.Id}/message?scope=all"))!.Text);

        await c.PostAsJsonAsync($"/api/trips/{t.Id}/bookings", new BookingInput(" ", null, null, null)).Invalid("code");
        await c.PostAsJsonAsync($"/api/trips/{t.Id}/bookings", new BookingInput("A1", null, [Guid.NewGuid()], null)).Invalid("participantIds");

        // Usunięcie uczestnika zdejmuje go z rezerwacji; usunięcie rezerwacji.
        d = await c.DeleteAsync($"/api/trips/{t.Id}/participants/{krzysiek}").Ok<TripDetails>();
        Assert.Equal(["Mariusz"], d.Bookings.Single(x => x.Code == "XNDQFY").People);
        d = await c.DeleteAsync($"/api/trips/{t.Id}/bookings/{id}").Ok<TripDetails>();
        Assert.Equal(["XNAGMI"], d.Bookings.Select(x => x.Code));
    }

    [Fact]
    public async Task Everyone_on_all_flights_and_booking_code_at_participant()
    {
        var t = await c.CreateTrip();
        await c.PostAsJsonAsync($"/api/trips/{t.Id}/flights", Flight("LO 481", "WAW", "OSL", "07:55", "09:55")).Ok<TripDetails>();
        await c.PostAsJsonAsync($"/api/trips/{t.Id}/flights", Flight("RC 435", "OSL", "FAE", "11:15", "12:05")).Ok<TripDetails>();
        await c.PostAsJsonAsync($"/api/trips/{t.Id}/participants", new ParticipantInput("Ala Rezerwacyjna", null)).Ok<TripDetails>();
        var d = await c.PostAsJsonAsync($"/api/trips/{t.Id}/participants", new ParticipantInput("Ola Rezerwacyjna", null)).Ok<TripDetails>();

        d = await c.PostAsync($"/api/trips/{t.Id}/flights/assign-all", null).Ok<TripDetails>();
        Assert.All(d.Participants, p => Assert.Equal(2, p.FlightIds.Count()));

        var ala = d.Participants.First();
        ParticipantInput Edit(ParticipantDto p, string? code) => new(p.FullName, p.AmountDue, null, null, p.InsurancePolicy, p.PersonId, null, code);
        d = await c.PutAsJsonAsync($"/api/trips/{t.Id}/participants/{ala.Id}", Edit(ala, "xndqfy")).Ok<TripDetails>();
        Assert.Equal(["XNDQFY"], d.Participants.Single(p => p.Id == ala.Id).BookingCodes);
        Assert.Empty(d.Bookings.Single().FlightIds);                           // na wszystkie loty
        Assert.All(d.Flights, f => Assert.Equal(["Ola Rezerwacyjna"], f.WithoutBooking));
        Assert.Equal(2, d.Participants.Single(p => p.Id == ala.Id).FlightIds.Count());   // loty bez zmian (null)

        await c.PutAsJsonAsync($"/api/trips/{t.Id}/participants/{ala.Id}", Edit(ala, new string('X', 21))).Invalid("bookingCode");
    }
}
