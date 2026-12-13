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

    static FlightInput Flight(string number, string from, string to, string dep, string arr, string? booking = null) =>
        new(number, "", from, "", to, "", Day, TimeOnly.Parse(dep), null, TimeOnly.Parse(arr), BookingRef: booking);

    [Fact]
    public async Task Booking_ref_and_airport_notes_per_passenger()
    {
        var t = await c.CreateTrip();
        await c.PostAsJsonAsync($"/api/trips/{t.Id}/flights", Flight("LO 3904", "GDN", "WAW", "06:10", "07:05")).Ok<TripDetails>();
        var d = await c.PostAsJsonAsync($"/api/trips/{t.Id}/flights", Flight("LO 351", "WAW", "SZG", "09:40", "11:25", " xndqfy ")).Ok<TripDetails>();
        var gdn = d.Flights.First().Id;
        var waw = d.Flights.Last().Id;
        Assert.Equal("XNDQFY", d.Flights.Last().BookingRef);

        await c.PostAsJsonAsync($"/api/trips/{t.Id}/participants", new ParticipantInput("Piotr", null, [gdn, waw])).Ok<TripDetails>();
        d = await c.PostAsJsonAsync($"/api/trips/{t.Id}/participants", new ParticipantInput("Paweł", null, [waw])).Ok<TripDetails>();

        var notes = d.Flights.Last().Airport.ToList();
        Assert.Equal(2, notes.Count);
        Assert.Equal(("Na lotnisku najpóźniej o 08:10", false, (TimeOnly?)new TimeOnly(8, 10)), (notes[0].Text, notes[0].IsConnection, notes[0].BeAt));
        Assert.Equal(["Paweł"], notes[0].Names);
        Assert.Equal(("Przesiadka: WAW, 2 h 35 min", true), (notes[1].Text, notes[1].IsConnection));
        Assert.Equal(["Piotr"], notes[1].Names);
        Assert.Empty(d.Flights.First().Airport.Single().Names);           // dolot – jedna informacja dla wszystkich

        // Numer rezerwacji nie trafia na WhatsAppa.
        var msg = (await c.GetFromJsonAsync<MessageDto>($"/api/trips/{t.Id}/message"))!.Text;
        Assert.DoesNotContain("XNDQFY", msg);
        Assert.Contains("⏰ Na lotnisku najpóźniej o 04:40", msg);

        await c.PostAsJsonAsync($"/api/trips/{t.Id}/flights", Flight("X1", "WAW", "SZG", "09:40", "11:25", new string('A', 21))).Invalid("bookingRef");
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
}
