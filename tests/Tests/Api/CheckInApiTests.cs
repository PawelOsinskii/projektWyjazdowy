using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Api.Data;
using Api.Endpoints;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Tests.Api;

/// <summary>Odprawy (checklista organizatora, panel uczestnika) i karty pokładowe. Zegar testów: 10.01.2027, 12:00.</summary>
[Collection("api")]
public class CheckInApiTests(ApiFactory api)
{
    readonly HttpClient c = api.CreateClient();
    static readonly byte[] Pdf = "%PDF-1.4 karta"u8.ToArray();
    static string Unique(string s) => $"{s}{Guid.NewGuid().ToString()[..6]}";

    static ByteArrayContent File(byte[] b, string type = "application/octet-stream")
    {
        var content = new ByteArrayContent(b);
        content.Headers.ContentType = new MediaTypeHeaderValue(type);
        return content;
    }

    /// <summary>Wyjazd z lotem LOT (odprawa otwarta: 11.01 10:00, od 09.01 22:00) i Ryanair (20.01 – odprawa od 17.01), dwie osoby.</summary>
    async Task<(TripDetails Trip, Guid Lot, Guid Fr, ParticipantDto Me, ParticipantDto Other, string Token)> Setup()
    {
        var last = Unique("Zieliński");
        var person = (await c.PostAsJsonAsync("/api/people", new PersonInput("Mariusz", last, null, null, "", "", []))
            .Ok<List<PersonDto>>()).Single(p => p.LastName == last);
        var t = await c.CreateTrip();
        await c.PostAsJsonAsync($"/api/trips/{t.Id}/flights",
            new FlightInput("LO 481", "", "WAW", "Warszawa", "OSL", "Oslo", new(2027, 1, 11), new(10, 0), null, new(12, 0))).Ok<TripDetails>();
        await c.PostAsJsonAsync($"/api/trips/{t.Id}/flights",
            new FlightInput("FR 1063", "", "OSL", "Oslo", "WAW", "Warszawa", new(2027, 1, 20), new(16, 25), null, new(18, 10))).Ok<TripDetails>();
        await c.PostAsJsonAsync($"/api/trips/{t.Id}/participants", new ParticipantInput(null, null, PersonId: person.Id)).Ok<TripDetails>();
        await c.PostAsJsonAsync($"/api/trips/{t.Id}/participants", new ParticipantInput(Unique("Krzysztof "), null)).Ok<TripDetails>();
        var d = await c.PostAsync($"/api/trips/{t.Id}/flights/assign-all", null).Ok<TripDetails>();
        var token = (await c.GetFromJsonAsync<LinkDto>($"/api/people/{person.Id}/link"))!.Token;
        return (d, d.Flights.Single(f => f.Number == "LO 481").Id, d.Flights.Single(f => f.Number == "FR 1063").Id,
            d.Participants.Single(p => p.PersonId == person.Id), d.Participants.Single(p => p.PersonId != person.Id), token);
    }

    [Fact]
    public async Task Organizer_checklist_reminders_marking_and_boarding_passes()
    {
        var (t, lot, fr, me, other, _) = await Setup();
        var lotList = t.CheckIns.Single(x => x.FlightId == lot);
        Assert.Equal(("open", 36, 2), (lotList.State, lotList.OpensBeforeHours, lotList.Pending));
        var frList = t.CheckIns.Single(x => x.FlightId == fr);
        Assert.Equal(("notYet", 72), (frList.State, frList.OpensBeforeHours));
        var reminder = Assert.Single(t.CheckInReminders);
        Assert.True(reminder.Open);
        Assert.Contains("bez odprawy: 2 osoby", reminder.Text);
        var listed = (await c.GetFromJsonAsync<List<TripListItem>>("/api/trips"))!.Single(x => x.Id == t.Id);
        Assert.Equal(new CheckInAlertDto("odprawa otwarta (2 osoby)", true), listed.CheckIn);
        Assert.Equal(1, listed.DaysUntil);   // wylot 11.01, dziś 10.01

        // karta przed odprawą – nie
        await c.PutAsync($"/api/trips/{t.Id}/flights/{lot}/check-ins/{other.Id}/pass", File(Pdf)).Fails(HttpStatusCode.BadRequest);

        var d = await c.PostAsync($"/api/trips/{t.Id}/flights/{lot}/check-ins/{other.Id}", null).Ok<TripDetails>();
        var row = d.CheckIns.Single(x => x.FlightId == lot).People.Single(p => p.ParticipantId == other.Id);
        Assert.Equal((true, "organizer", false), (row.Done, row.DoneBy, row.HasPass));
        await c.PostAsync($"/api/trips/{t.Id}/flights/{lot}/check-ins/{other.Id}", null).Ok<TripDetails>();   // drugi raz – bez zmian

        // pliki: nie-PDF/obraz i za duży – odrzucone; PDF – przyjęty, pobranie inline
        await c.PutAsync($"/api/trips/{t.Id}/flights/{lot}/check-ins/{other.Id}/pass", File("<html>"u8.ToArray())).Fails(HttpStatusCode.BadRequest);
        await c.PutAsync($"/api/trips/{t.Id}/flights/{lot}/check-ins/{other.Id}/pass", File(new byte[5 * 1024 * 1024 + 1])).Fails(HttpStatusCode.BadRequest);
        d = await c.PutAsync($"/api/trips/{t.Id}/flights/{lot}/check-ins/{other.Id}/pass", File(Pdf)).Ok<TripDetails>();
        Assert.True(d.CheckIns.Single(x => x.FlightId == lot).People.Single(p => p.ParticipantId == other.Id).HasPass);
        var file = await c.GetAsync($"/api/trips/{t.Id}/flights/{lot}/check-ins/{other.Id}/pass");
        Assert.Equal(HttpStatusCode.OK, file.StatusCode);
        Assert.Equal("application/pdf", file.Content.Headers.ContentType?.MediaType);
        Assert.Equal(Pdf, await file.Content.ReadAsByteArrayAsync());
        Assert.Equal("inline", file.Content.Headers.ContentDisposition?.DispositionType ?? file.Headers.GetValues("Content-Disposition").Single().Split(';')[0]);
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.CreateAnonymousClient().GetAsync($"/api/trips/{t.Id}/flights/{lot}/check-ins/{other.Id}/pass")).StatusCode);

        // usunięcie karty, potem cofnięcie odprawy
        d = await c.DeleteAsync($"/api/trips/{t.Id}/flights/{lot}/check-ins/{other.Id}/pass").Ok<TripDetails>();
        Assert.False(d.CheckIns.Single(x => x.FlightId == lot).People.Single(p => p.ParticipantId == other.Id).HasPass);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/api/trips/{t.Id}/flights/{lot}/check-ins/{other.Id}/pass")).StatusCode);
        d = await c.DeleteAsync($"/api/trips/{t.Id}/flights/{lot}/check-ins/{other.Id}").Ok<TripDetails>();
        Assert.Equal(2, d.CheckIns.Single(x => x.FlightId == lot).Pending);

        // „wszyscy odprawieni” – przypomnienie znika
        d = await c.PostAsync($"/api/trips/{t.Id}/flights/{lot}/check-ins", null).Ok<TripDetails>();
        Assert.Equal(0, d.CheckIns.Single(x => x.FlightId == lot).Pending);
        Assert.Empty(d.CheckInReminders);
        Assert.Null((await c.GetFromJsonAsync<List<TripListItem>>("/api/trips"))!.Single(x => x.Id == t.Id).CheckIn);

        // odpięcie od lotu usuwa odprawę
        d = await c.PutAsJsonAsync($"/api/trips/{t.Id}/participants/{other.Id}", new ParticipantInput(other.FullName, null, [fr])).Ok<TripDetails>();
        Assert.DoesNotContain(d.CheckIns.Single(x => x.FlightId == lot).People, p => p.ParticipantId == other.Id);
        // osoba spoza lotu – nie
        await c.PostAsync($"/api/trips/{t.Id}/flights/{lot}/check-ins/{other.Id}", null).Fails(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Participant_marks_own_check_in_uploads_and_sees_only_own_pass()
    {
        var (t, lot, fr, me, other, token) = await Setup();
        var anon = api.CreateAnonymousClient();
        var p = (await anon.GetFromJsonAsync<PanelDto>($"/api/panel/{token}"))!;
        var f = p.Nearest!.Flights.Single(x => x.Id == lot);
        Assert.Equal((true, false, false, false, 36), (f.CheckInOpen, f.CheckInDone, f.HasPass, f.CanUploadPass, f.CheckInOpensBeforeHours));

        var baseUrl = $"/api/panel/{token}/trips/{t.Id}/flights";
        // Ryanair jeszcze nie otwarty; karta przed odprawą – nie
        await anon.PostAsync($"{baseUrl}/{fr}/check-in", null).Fails(HttpStatusCode.BadRequest);
        await anon.PutAsync($"{baseUrl}/{lot}/pass", File(Pdf)).Fails(HttpStatusCode.BadRequest);

        p = await anon.PostAsync($"{baseUrl}/{lot}/check-in", null).Ok<PanelDto>();
        f = p.Nearest!.Flights.Single(x => x.Id == lot);
        Assert.Equal((true, true), (f.CheckInDone, f.CanUploadPass));
        var org = await c.GetFromJsonAsync<TripDetails>($"/api/trips/{t.Id}");
        Assert.Equal("participant", org!.CheckIns.Single(x => x.FlightId == lot).People.Single(x => x.ParticipantId == me.Id).DoneBy);

        p = await anon.PutAsync($"{baseUrl}/{lot}/pass", File(Pdf, "application/pdf")).Ok<PanelDto>();
        Assert.True(p.Nearest!.Flights.Single(x => x.Id == lot).HasPass);
        Assert.Equal(Pdf, await anon.GetByteArrayAsync($"{baseUrl}/{lot}/pass"));
        // organizator widzi kartę uczestnika
        Assert.Equal(Pdf, await c.GetByteArrayAsync($"/api/trips/{t.Id}/flights/{lot}/check-ins/{me.Id}/pass"));

        // karta innej osoby: organizator wgrywa Krzysztofowi – panel Mariusza jej nie widzi i nie ma do niej drogi
        await c.PostAsync($"/api/trips/{t.Id}/flights/{fr}/check-ins/{other.Id}", null).Ok<TripDetails>();
        await c.PutAsync($"/api/trips/{t.Id}/flights/{fr}/check-ins/{other.Id}/pass", File("%PDF-cudza"u8.ToArray())).Ok<TripDetails>();
        Assert.Equal(HttpStatusCode.NotFound, (await anon.GetAsync($"{baseUrl}/{fr}/pass")).StatusCode);
        Assert.DoesNotContain("cudza", await anon.GetStringAsync($"/api/panel/{token}"));
        // obcy wyjazd / lot – 404, zły link – 404
        var foreign = await c.CreateTrip();
        Assert.Equal(HttpStatusCode.NotFound, (await anon.PostAsync($"/api/panel/{token}/trips/{foreign.Id}/flights/{lot}/check-in", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await anon.GetAsync($"/api/panel/{new string('x', 32)}/trips/{t.Id}/flights/{lot}/pass")).StatusCode);

        // cofnięcie odprawy usuwa też kartę
        p = await anon.DeleteAsync($"{baseUrl}/{lot}/check-in").Ok<PanelDto>();
        Assert.Equal((false, false), (p.Nearest!.Flights.Single(x => x.Id == lot).CheckInDone, p.Nearest.Flights.Single(x => x.Id == lot).HasPass));
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/api/trips/{t.Id}/flights/{lot}/check-ins/{me.Id}/pass")).StatusCode);
    }

    [Fact]
    public async Task Passes_are_hidden_and_deleted_36_hours_after_return()
    {
        var (t, lot, fr, me, _, token) = await Setup();
        await c.PostAsync($"/api/trips/{t.Id}/flights/{lot}/check-ins/{me.Id}", null).Ok<TripDetails>();
        await c.PutAsync($"/api/trips/{t.Id}/flights/{lot}/check-ins/{me.Id}/pass", File(Pdf)).Ok<TripDetails>();
        // wyjazd przesunięty w przeszłość: powrót 05.01 → karty do 07.01 12:00 (dziś 10.01)
        await c.DeleteAsync($"/api/trips/{t.Id}/flights/{fr}").Ok<TripDetails>();
        var d = await c.PutAsJsonAsync($"/api/trips/{t.Id}/flights/{lot}",
            new FlightInput("LO 481", "", "WAW", "Warszawa", "OSL", "Oslo", new(2027, 1, 5), new(10, 0), null, new(12, 0))).Ok<TripDetails>();
        Assert.False(d.CheckIns.Single().People.Single(p => p.ParticipantId == me.Id).HasPass);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/api/trips/{t.Id}/flights/{lot}/check-ins/{me.Id}/pass")).StatusCode);
        await c.PutAsync($"/api/trips/{t.Id}/flights/{lot}/check-ins/{me.Id}/pass", File(Pdf)).Fails(HttpStatusCode.BadRequest);

        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<Db>();
        var checkInId = (await db.Set<Domain.FlightCheckIn>().SingleAsync(x => x.FlightId == lot && EF.Property<Guid>(x, "ParticipantId") == me.Id)).Id;
        Assert.True(await db.BoardingPasses.AnyAsync(x => x.Id == checkInId));
        Assert.True(await CheckInEndpoints.CleanupPasses(db) >= 1);
        Assert.False(await db.BoardingPasses.AnyAsync(x => x.Id == checkInId));
    }
}
