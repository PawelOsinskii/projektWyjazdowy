using System.Net;
using System.Net.Http.Json;
using Api.Endpoints;
using Xunit;

namespace Tests.Api;

[Collection("api")]
public class PanelApiTests(ApiFactory api)
{
    readonly HttpClient c = api.CreateClient();
    static readonly DateOnly Day = new(2027, 9, 22);
    static string Unique(string s) => $"{s}{Guid.NewGuid().ToString()[..6]}";

    [Fact]
    public async Task Panel_shows_my_trip_and_never_amounts_or_sensitive_data()
    {
        var last = Unique("Zieliński");
        var me = (await c.PostAsJsonAsync("/api/people", new PersonInput("Mariusz", last, null, "44051401359", "", "",
            [new DocumentInput(null, "passport", "EA7777777", new(2027, 9, 23))])).Ok<List<PersonDto>>()).Single(p => p.LastName == last);

        var t = await c.CreateTrip(price: 3987);
        await c.PostAsJsonAsync($"/api/trips/{t.Id}/flights",
            new FlightInput("LO 481", "", "WAW", "Warszawa", "OSL", "Oslo", Day, new(7, 55), null, new(9, 55))).Ok<TripDetails>();
        var d = await c.PostAsJsonAsync($"/api/trips/{t.Id}/participants", new ParticipantInput(null, 4321, PersonId: me.Id, BookingCode: "MINE11")).Ok<TripDetails>();
        d = await c.PostAsJsonAsync($"/api/trips/{t.Id}/participants", new ParticipantInput(Unique("Inny "), null, BookingCode: "OTHER22")).Ok<TripDetails>();
        d = await c.PostAsync($"/api/trips/{t.Id}/flights/assign-all", null).Ok<TripDetails>();
        var mine = d.Participants.Single(p => p.PersonId == me.Id);
        var other = d.Participants.Single(p => p.PersonId != me.Id);
        await c.PostAsJsonAsync($"/api/trips/{t.Id}/participants/{mine.Id}/payments", new PaymentInput(1234, Day.AddDays(-100))).Ok<TripDetails>();
        await c.PostAsJsonAsync($"/api/trips/{t.Id}/costs", new CostInput(Domain.CostCategory.OtherId, "Bus", 7654, false, false)).Ok<TripDetails>();
        await c.PostAsJsonAsync($"/api/trips/{t.Id}/hotels", new HotelInput("Hafnia", "Áarvegur 4", "Tórshavn", Day, Day.AddDays(3), null, null, null,
            Price: 5555, Rooms: [new(null, "Pokój 1", 2, "łóżko małżeńskie", 2222, [mine.Id, other.Id])])).Ok<TripDetails>();
        await c.PutAsJsonAsync($"/api/trips/{t.Id}/insurance", new InsuranceInput("Warta", "POL-1", "+48 22 000 00 00")).Ok<TripDetails>();

        var token = (await c.GetFromJsonAsync<LinkDto>($"/api/people/{me.Id}/link"))!.Token;
        var raw = await c.GetStringAsync($"/api/panel/{token}");
        foreach (var secret in new[] { "44051401359", "EA7777777", "OTHER22", "3987", "4321", "1234", "3087", "7654", "5555", "2222", "amount", "payment", "pesel" })
            Assert.DoesNotContain(secret, raw, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(new PanelToPayDto(false, null, null), (await c.GetFromJsonAsync<PanelDto>($"/api/panel/{token}"))!.Nearest!.ToPay);

        // Budżet potwierdzony: tylko własna dopłata (4321 − 1234) i własne wpłaty – nadal bez kosztów, ceny i cudzych kwot.
        await c.PutAsJsonAsync($"/api/trips/{t.Id}/guests", new GuestInfoInput(20, null, false, true)).Ok<TripDetails>();
        raw = await c.GetStringAsync($"/api/panel/{token}");
        foreach (var secret in new[] { "44051401359", "EA7777777", "OTHER22", "3987", "7654", "5555", "2222", "amount", "payment", "pesel" })
            Assert.DoesNotContain(secret, raw, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(new PanelToPayDto(true, 3087, 1234), (await c.GetFromJsonAsync<PanelDto>($"/api/panel/{token}"))!.Nearest!.ToPay);

        var p = (await c.GetFromJsonAsync<PanelDto>($"/api/panel/{token}"))!;
        Assert.Equal("Mariusz", p.FirstName);
        var trip = p.Nearest!;
        Assert.Equal(t.Id, trip.Id);
        var f = trip.Flights.Single();
        Assert.Equal(("Na lotnisku najpóźniej o 06:25", "LOT"), (f.Airport!.Text, f.Airline));
        Assert.Equal(["MINE11"], f.BookingCodes);
        Assert.Equal(["Pokój 1", other.FullName], [trip.Hotels.Single().MyRoom!.Name, trip.Hotels.Single().MyRoom!.Roommates.Single()]);
        Assert.Equal([other.FullName], trip.Companions);
        Assert.Equal("POL-1", trip.Insurance!.Policy);
        Assert.Equal("wygasa przed powrotem z wyjazdu " + t.Name, p.Documents.Single().Warning);

        // Nowy link – stary przestaje działać.
        var renewed = (await (await c.PostAsync($"/api/people/{me.Id}/link", null)).Content.ReadFromJsonAsync<LinkDto>())!.Token;
        Assert.NotEqual(token, renewed);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/api/panel/{token}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync($"/api/panel/{renewed}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/api/panel/krotki")).StatusCode);
    }

    [Fact]
    public async Task Messages_to_organizer_and_organizer_contact()
    {
        await c.PutAsJsonAsync("/api/organizer", new OrganizerInput("Paweł", "abc")).Invalid("phone");
        var o = await c.PutAsJsonAsync("/api/organizer", new OrganizerInput("Paweł", "600 100 200")).Ok<OrganizerDto>();
        Assert.Equal("48600100200", o.WhatsApp);

        var last = Unique("Nadawca");
        var me = (await c.PostAsJsonAsync("/api/people", new PersonInput("Ola", last, null, null, "", "", [])).Ok<List<PersonDto>>())
            .Single(p => p.LastName == last);
        var token = (await c.GetFromJsonAsync<LinkDto>($"/api/people/{me.Id}/link"))!.Token;
        Assert.Equal("Paweł", (await c.GetFromJsonAsync<PanelDto>($"/api/panel/{token}"))!.Organizer.Name);

        await c.PostAsJsonAsync($"/api/panel/{token}/messages", new PanelMessageInput("  ", null)).Invalid("text");
        await c.PostAsJsonAsync($"/api/panel/{token}/messages", new PanelMessageInput("x", Guid.NewGuid())).Invalid("tripId");
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync($"/api/panel/{token}/messages", new PanelMessageInput("Mam nowy paszport", null))).StatusCode);

        var list = (await c.GetFromJsonAsync<List<MessageItemDto>>("/api/messages"))!;
        var m = list.First(x => x.PersonId == me.Id);
        Assert.Equal(($"Ola {last}", "Mam nowy paszport", false), (m.PersonName, m.Text, m.Read));
        list = await c.PostAsync($"/api/messages/{m.Id}/read", null).Ok<List<MessageItemDto>>();
        Assert.True(list.First(x => x.Id == m.Id).Read);

        // Usunięcie osoby usuwa jej wiadomości (RODO).
        await c.DeleteAsync($"/api/people/{me.Id}").Ok<List<PersonDto>>();
        Assert.DoesNotContain(await c.GetFromJsonAsync<List<MessageItemDto>>("/api/messages") ?? [], x => x.PersonId == me.Id);
    }

    [Fact]
    public async Task Calendars_for_organizer_and_participant()
    {
        var last = Unique("Kalendarz");
        var me = (await c.PostAsJsonAsync("/api/people", new PersonInput("Ola", last, null, null, "", "", [])).Ok<List<PersonDto>>()).Single(p => p.LastName == last);
        var t = await c.CreateTrip(price: 2000);
        await c.PostAsJsonAsync($"/api/trips/{t.Id}/flights",
            new FlightInput("LO 573", "", "WAW", "Warszawa", "BEG", "Belgrad", Day, new(14, 55), null, new(16, 35))).Ok<TripDetails>();
        await c.PostAsJsonAsync($"/api/trips/{t.Id}/participants", new ParticipantInput(null, 1777, PersonId: me.Id, BookingCode: "CAL123")).Ok<TripDetails>();
        await c.PostAsJsonAsync($"/api/trips/{t.Id}/participants", new ParticipantInput(Unique("Obcy "), null, BookingCode: "NOTME9")).Ok<TripDetails>();
        await c.PostAsync($"/api/trips/{t.Id}/flights/assign-all", null).Ok<TripDetails>();

        var org = await c.GetAsync($"/api/trips/{t.Id}/calendar.ics");
        Assert.Equal("text/calendar", org.Content.Headers.ContentType!.MediaType);
        var orgIcs = (await org.Content.ReadAsStringAsync()).Replace("\r\n ", "");
        Assert.Contains("DTSTART:" + "20270922T125500Z", orgIcs);
        Assert.Contains("LO 573", orgIcs);

        var token = (await c.GetFromJsonAsync<LinkDto>($"/api/people/{me.Id}/link"))!.Token;
        var anon = api.CreateAnonymousClient();
        var ics = (await anon.GetStringAsync($"/api/panel/{token}/calendar.ics")).Replace("\r\n ", "");
        Assert.Contains("LO 573", ics);
        Assert.Contains("CAL123", ics);
        Assert.DoesNotContain("NOTME9", ics);
        Assert.DoesNotContain("1777", ics);
        Assert.DoesNotContain("2000", ics);
        Assert.Equal(HttpStatusCode.NotFound, (await anon.GetAsync("/api/panel/xxxxxxxxxxxxxxxxxxxxxxxxxxxx/calendar.ics")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync($"/api/trips/{t.Id}/calendar.ics")).StatusCode);
    }

    [Fact]
    public async Task Weather_climate_for_far_trip_forecast_for_near_and_panel_only_own_trips()
    {
        var far = await c.CreateTrip(price: 0);
        await c.PostAsJsonAsync($"/api/trips/{far.Id}/hotels", new HotelInput("Nobel", "Višegradska 23", "Belgrad", new(2027, 6, 16), new(2027, 6, 17), 44.8, 20.46, null)).Ok<TripDetails>();
        var w = await c.GetFromJsonAsync<WeatherDto>($"/api/trips/{far.Id}/weather");
        var p = Assert.Single(w!.Places);
        Assert.Equal(("Belgrad", "climate"), (p.Name, p.Mode));
        Assert.Contains("w dzień ok. 28°C", p.ClimateText);

        var near = await c.CreateTrip(price: 0);   // „dziś” w testach: 10.01.2027
        await c.PostAsJsonAsync($"/api/trips/{near.Id}/hotels", new HotelInput("Hotel", "", "Werona", new(2027, 1, 12), new(2027, 1, 14), 45.44, 10.99, null)).Ok<TripDetails>();
        var n = Assert.Single((await c.GetFromJsonAsync<WeatherDto>($"/api/trips/{near.Id}/weather"))!.Places);
        Assert.Equal("forecast", n.Mode);
        Assert.Equal(new ForecastDayDto(new(2027, 1, 12), n.Days[0].Day, "☀️", "słonecznie", 24, 13, 10), n.Days[0]);

        var last = Unique("Pogoda");
        var me = (await c.PostAsJsonAsync("/api/people", new PersonInput("Ola", last, null, null, "", "", [])).Ok<List<PersonDto>>()).Single(x => x.LastName == last);
        await c.PostAsJsonAsync($"/api/trips/{far.Id}/participants", new ParticipantInput(null, null, PersonId: me.Id)).Ok<TripDetails>();
        var token = (await c.GetFromJsonAsync<LinkDto>($"/api/people/{me.Id}/link"))!.Token;
        var anon = api.CreateAnonymousClient();
        Assert.Equal("climate", (await anon.GetFromJsonAsync<WeatherDto>($"/api/panel/{token}/trips/{far.Id}/weather"))!.Places[0].Mode);
        Assert.Equal(HttpStatusCode.OK, (await anon.GetAsync($"/api/panel/{token}/trips/{near.Id}/weather")).StatusCode);   // widoczny dla gości
        await c.PutAsJsonAsync($"/api/trips/{near.Id}/guests", new GuestInfoInput(20, null, false, false)).Ok<TripDetails>();
        Assert.Equal(HttpStatusCode.NotFound, (await anon.GetAsync($"/api/panel/{token}/trips/{near.Id}/weather")).StatusCode);
    }

    [Fact]
    public async Task Meeting_and_announcements_show_in_panel()
    {
        var last = Unique("Zbiórka");
        var me = (await c.PostAsJsonAsync("/api/people", new PersonInput("Ola", last, null, null, "", "", [])).Ok<List<PersonDto>>()).Single(x => x.LastName == last);
        var t = await c.CreateTrip(price: 0);
        await c.PostAsJsonAsync($"/api/trips/{t.Id}/participants", new ParticipantInput(null, null, PersonId: me.Id)).Ok<TripDetails>();
        var d = await c.PutAsJsonAsync($"/api/trips/{t.Id}/meeting", new MeetingInput(" Lotnisko Chopina, Terminal A ", Day, new(12, 30), "przy kasach LOT")).Ok<TripDetails>();
        Assert.Equal("Lotnisko Chopina, Terminal A", d.Meeting!.Place);
        await c.PutAsJsonAsync($"/api/trips/{t.Id}/meeting", new MeetingInput(new string('x', 301), null, null, null)).Invalid("place");
        var id = Guid.NewGuid();
        d = await c.PostAsJsonAsync($"/api/trips/{t.Id}/announcements", new AnnouncementInput("Kolacja o 20:00", id)).Ok<TripDetails>();
        d = await c.PostAsJsonAsync($"/api/trips/{t.Id}/announcements", new AnnouncementInput("Kolacja o 20:00", id)).Ok<TripDetails>();   // powtórzenie
        Assert.Single(d.Announcements!);
        await c.PostAsJsonAsync($"/api/trips/{t.Id}/announcements", new AnnouncementInput(" ")).Invalid("text");

        var token = (await c.GetFromJsonAsync<LinkDto>($"/api/people/{me.Id}/link"))!.Token;
        var p = (await api.CreateAnonymousClient().GetFromJsonAsync<PanelDto>($"/api/panel/{token}"))!;
        var trip = new[] { p.Nearest }.Concat(p.Upcoming).Concat(p.History).Single(x => x is not null && x.Id == t.Id)!;
        Assert.Contains("Lotnisko Chopina", trip.Meeting!.Text);
        Assert.Equal("Kolacja o 20:00", Assert.Single(trip.Announcements!).Text);

        d = await c.PutAsJsonAsync($"/api/trips/{t.Id}/packing", new PackingInput("- Szalik\n\n Bilet ")).Ok<TripDetails>();
        Assert.Equal("Szalik\nBilet", d.Packing);
        Assert.DoesNotContain("Leki", d.Packing);
        Assert.Contains("Leki", d.PackingSuggestions!);
        p = (await api.CreateAnonymousClient().GetFromJsonAsync<PanelDto>($"/api/panel/{token}"))!;
        Assert.Equal(["Szalik", "Bilet"], new[] { p.Nearest }.Concat(p.Upcoming).Concat(p.History).Single(x => x is not null && x.Id == t.Id)!.Packing!);

        d = await c.DeleteAsync($"/api/trips/{t.Id}/announcements/{id}").Ok<TripDetails>();
        Assert.Empty(d.Announcements!);
    }
}
