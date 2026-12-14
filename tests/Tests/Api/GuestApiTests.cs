using System.Net;
using System.Net.Http.Json;
using Api.Endpoints;
using Xunit;

namespace Tests.Api;

[Collection("api")]
public class GuestApiTests(ApiFactory api)
{
    readonly HttpClient c = api.CreateClient();
    static string Unique(string name) => $"{name} {Guid.NewGuid():N}"[..(name.Length + 9)];

    [Fact]
    public async Task Guest_page_shows_visible_trips_with_guest_price_and_signed_count_only()
    {
        var name = Unique("Belgrad");
        var t = await c.CreateTrip(price: 3987, name: name);
        Assert.True(t.Guests.ShowToGuests);                    // organizowany – domyślnie widoczny dla gości
        Assert.Equal(20, t.Guests.MaxPeople);
        var guestName = Unique("Jan Gość");
        var orgName = Unique("Org Anizator");
        await c.AddParticipant(t.Id, guestName);
        await c.PostAsJsonAsync($"/api/trips/{t.Id}/participants", new ParticipantInput(orgName, null, Organizer: true)).Ok<TripDetails>();
        await c.AddCost(t.Id, 7654);
        var d = await c.PutAsJsonAsync($"/api/trips/{t.Id}/guests", new GuestInfoInput(12, 2499, true, false)).Ok<TripDetails>();
        Assert.Equal(new GuestInfoDto(12, 2499, true, false, 1), d.Guests);

        var hiddenName = Unique("Ukryty");
        var hidden = await c.CreateTrip(name: hiddenName);
        await c.PutAsJsonAsync($"/api/trips/{hidden.Id}/guests", new GuestInfoInput(20, null, false, false)).Ok<TripDetails>();
        var family = await c.CreateTrip(organized: false, name: Unique("Rodzina"));
        Assert.False(family.Guests.ShowToGuests);

        var token = (await c.GetFromJsonAsync<LinkDto>("/api/guest-link"))!.Token;
        Assert.Equal(token, (await c.GetFromJsonAsync<LinkDto>("/api/guest-link"))!.Token);   // stały, dopóki nie „Nowy link”
        var anon = api.CreateAnonymousClient();
        var raw = await anon.GetStringAsync($"/api/guest/{token}");
        foreach (var secret in new[] { "3987", "7654", guestName, orgName, hiddenName, family.Name })
            Assert.DoesNotContain(secret, raw);
        var g = (await anon.GetFromJsonAsync<GuestDto>($"/api/guest/{token}"))!.Trips.Single(x => x.Id == t.Id);
        Assert.Equal((name, 2499m, 1, 12, false), (g.Name, g.GuestPrice!.Value, g.Signed, g.MaxPeople, g.Full));

        var renewed = (await c.PostAsync("/api/guest-link", null).Ok<LinkDto>()).Token;
        Assert.Equal(HttpStatusCode.NotFound, (await anon.GetAsync($"/api/guest/{token}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anon.GetAsync($"/api/guest/{renewed}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await anon.GetAsync("/api/guest/krotki")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/guest-link")).StatusCode);
    }

    [Fact]
    public async Task Guest_settings_are_validated_and_only_for_organized_trips()
    {
        var t = await c.CreateTrip();
        await c.PutAsJsonAsync($"/api/trips/{t.Id}/guests", new GuestInfoInput(0, null, true, false)).Invalid("maxPeople");
        await c.PutAsJsonAsync($"/api/trips/{t.Id}/guests", new GuestInfoInput(10, -1, true, false)).Invalid("guestPrice");
        var family = await c.CreateTrip(organized: false);
        await c.PutAsJsonAsync($"/api/trips/{family.Id}/guests", new GuestInfoInput(10, null, true, false)).Invalid("showToGuests");
        var d = await c.PutAsJsonAsync($"/api/trips/{t.Id}/guests", new GuestInfoInput(10, 0, true, false)).Ok<TripDetails>();
        Assert.Null(d.Guests.GuestPrice);                           // 0 – bez ceny dla gości
        var list = (await c.GetFromJsonAsync<List<TripListItem>>("/api/trips"))!.Single(x => x.Id == t.Id);
        Assert.Equal((0, 10), (list.Signed!.Value, list.MaxPeople!.Value));
    }

    [Fact]
    public async Task Participant_panel_lists_other_trips_without_the_ones_person_is_on()
    {
        var last = Unique("Zapisany");
        var me = (await c.PostAsJsonAsync("/api/people", new PersonInput("Ola", last, null, null, "", "", [])).Ok<List<PersonDto>>())
            .Single(p => p.LastName == last);
        var mine = await c.CreateTrip(name: Unique("Mój"));
        await c.PostAsJsonAsync($"/api/trips/{mine.Id}/participants", new ParticipantInput(null, null, PersonId: me.Id)).Ok<TripDetails>();
        var other = await c.CreateTrip(name: Unique("Inny"));
        var token = (await c.GetFromJsonAsync<LinkDto>($"/api/people/{me.Id}/link"))!.Token;
        var p = (await c.GetFromJsonAsync<PanelDto>($"/api/panel/{token}"))!;
        Assert.Contains(p.OtherTrips, x => x.Id == other.Id);
        Assert.DoesNotContain(p.OtherTrips, x => x.Id == mine.Id);
    }

    [Fact]
    public async Task Guest_trip_page_has_conditions_and_program_without_secrets()
    {
        var t = await c.CreateTrip(price: 3987, name: Unique("Strona"));
        var guestName = Unique("Jan Tajny");
        await c.AddParticipant(t.Id, guestName);
        await c.PostAsJsonAsync($"/api/trips/{t.Id}/plan", new PlanItemInput(new(2027, 6, 16), new(21, 0), "Mecz Polska – Serbia",
            "opis tylko dla uczestników", "activity", null, "", "", null, null, null)).Ok<TripDetails>();
        var d = await c.PutAsJsonAsync($"/api/trips/{t.Id}/guests", new GuestInfoInput(3, 2499, true, false,
            "lot z bagażem\nhotel 4 noce", "jedzenie", "passport", new(2027, 3, 15), 500, new(2027, 3, 20))).Ok<TripDetails>();
        Assert.Equal(("passport", 500m), (d.Guests.Document, d.Guests.Deposit!.Value));
        await c.PutAsJsonAsync($"/api/trips/{t.Id}/guests", new GuestInfoInput(3, 2499, true, false, Deposit: -1)).Invalid("deposit");
        await c.PutAsJsonAsync($"/api/trips/{t.Id}/guests", new GuestInfoInput(3, 2499, true, false, Document: "visa")).Invalid("document");

        var token = (await c.GetFromJsonAsync<LinkDto>("/api/guest-link"))!.Token;
        var anon = api.CreateAnonymousClient();
        var raw = await anon.GetStringAsync($"/api/guest/{token}/trips/{t.Id}");
        foreach (var secret in new[] { "3987", guestName, "opis tylko dla uczestników" }) Assert.DoesNotContain(secret, raw);
        var g = (await anon.GetFromJsonAsync<GuestTripDetailsDto>($"/api/guest/{token}/trips/{t.Id}"))!;
        Assert.Equal(["lot z bagażem", "hotel 4 noce"], g.Included);
        Assert.Equal(("Potrzebny paszport", "Zostały 2 miejsca", true), (g.Document, g.Trip.Availability, g.Trip.Urgent));
        Assert.Equal(("Zapisy do 15.03.2027", "Zaliczka 500 zł do 20.03.2027"), (g.Trip.DeadlineText, g.Trip.DepositText));
        Assert.Equal(["21:00 Mecz Polska – Serbia"], Assert.Single(g.Program).Items);
        Assert.Equal(HttpStatusCode.OK, (await anon.GetAsync($"/api/guest/{token}/trips/{t.Id}/weather")).StatusCode);

        await c.PutAsJsonAsync($"/api/trips/{t.Id}/guests", new GuestInfoInput(3, 2499, false, false)).Ok<TripDetails>();
        Assert.Equal(HttpStatusCode.NotFound, (await anon.GetAsync($"/api/guest/{token}/trips/{t.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await anon.GetAsync($"/api/guest/{"x".PadLeft(30, 'x')}/trips/{t.Id}")).StatusCode);
    }
}
