using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Api.Data;
using Api.Endpoints;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Tests.Api;

/// <summary>Bilety i vouchery: osobne dla osoby albo wspólne; w panelu tylko swoje. Zegar testów: 10.01.2027, 12:00.</summary>
[Collection("api")]
public class TicketApiTests(ApiFactory api)
{
    readonly HttpClient c = api.CreateClient();
    static readonly byte[] Pdf = "%PDF-1.4 bilet"u8.ToArray();
    static string Unique(string s) => $"{s}{Guid.NewGuid().ToString()[..6]}";

    static ByteArrayContent File(byte[] b)
    {
        var content = new ByteArrayContent(b);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        return content;
    }

    async Task<(TripDetails Trip, ParticipantDto Me, ParticipantDto Other, string Token)> Setup()
    {
        var last = Unique("Zieliński");
        var person = (await c.PostAsJsonAsync("/api/people", new PersonInput("Mariusz", last, null, null, "", "", []))
            .Ok<List<PersonDto>>()).Single(p => p.LastName == last);
        var t = await c.CreateTrip();
        await c.PutAsJsonAsync($"/api/trips/{t.Id}", new TripInput(t.Name, true, 2, 0, StartDate: new(2027, 1, 15), EndDate: new(2027, 1, 18))).Ok<TripDetails>();
        await c.PostAsJsonAsync($"/api/trips/{t.Id}/participants", new ParticipantInput(null, null, PersonId: person.Id)).Ok<TripDetails>();
        var d = await c.PostAsJsonAsync($"/api/trips/{t.Id}/participants", new ParticipantInput(Unique("Krzysztof "), null)).Ok<TripDetails>();
        var token = (await c.GetFromJsonAsync<LinkDto>($"/api/people/{person.Id}/link"))!.Token;
        return (d, d.Participants.Single(p => p.PersonId == person.Id), d.Participants.Single(p => p.PersonId != person.Id), token);
    }

    [Fact]
    public async Task Organizer_uploads_tickets_participant_sees_own_and_shared_only()
    {
        var (t, me, other, token) = await Setup();
        await c.PostAsync($"/api/trips/{t.Id}/tickets?title=", File(Pdf)).Invalid("title");
        await c.PostAsync($"/api/trips/{t.Id}/tickets?title=Bilet&participantId={Guid.NewGuid()}", File(Pdf)).Invalid("participantId");
        await c.PostAsync($"/api/trips/{t.Id}/tickets?title=Bilet", File("tekst"u8.ToArray())).Fails(HttpStatusCode.BadRequest);

        await c.PostAsync($"/api/trips/{t.Id}/tickets?title=Bilet%20mecz&participantId={me.Id}", File(Pdf)).Ok<TripDetails>();
        await c.PostAsync($"/api/trips/{t.Id}/tickets?title=Bilet%20mecz&participantId={other.Id}", File("%PDF-cudzy"u8.ToArray())).Ok<TripDetails>();
        var d = await c.PostAsync($"/api/trips/{t.Id}/tickets?title=Voucher%20transfer", File(Pdf)).Ok<TripDetails>();
        Assert.Equal(3, d.Tickets!.Count());
        var theirs = d.Tickets!.Single(x => x.ParticipantId == other.Id);
        Assert.Equal(other.FullName, theirs.ParticipantName);

        var anon = api.CreateAnonymousClient();
        var p = (await anon.GetFromJsonAsync<PanelDto>($"/api/panel/{token}"))!;
        var mine = new[] { p.Nearest }.Concat(p.Upcoming).Single(x => x is not null && x.Id == t.Id)!.Tickets!.ToList();
        Assert.Equal(["Bilet mecz", "Voucher transfer"], mine.Select(x => x.Title));
        Assert.Equal([false, true], mine.Select(x => x.Shared));
        var file = await anon.GetAsync($"/api/panel/{token}/trips/{t.Id}/tickets/{mine[0].Id}");
        Assert.Equal(HttpStatusCode.OK, file.StatusCode);
        Assert.Equal(Pdf, await file.Content.ReadAsByteArrayAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await anon.GetAsync($"/api/panel/{token}/trips/{t.Id}/tickets/{theirs.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync($"/api/trips/{t.Id}/tickets/{theirs.Id}")).StatusCode);

        // usunięcie osoby usuwa jej bilet
        d = await c.DeleteAsync($"/api/trips/{t.Id}/participants/{other.Id}").Ok<TripDetails>();
        Assert.Equal(2, d.Tickets!.Count());
        d = await c.DeleteAsync($"/api/trips/{t.Id}/tickets/{mine[1].Id}").Ok<TripDetails>();
        Assert.Single(d.Tickets!);
    }

    [Fact]
    public async Task Tickets_are_deleted_36_hours_after_return()
    {
        var (t, me, _, _) = await Setup();
        var d = await c.PostAsync($"/api/trips/{t.Id}/tickets?title=Bilet&participantId={me.Id}", File(Pdf)).Ok<TripDetails>();
        var id = d.Tickets!.Single().Id;
        // powrót 05.01 → pliki do 07.01 12:00 (dziś 10.01)
        await c.PutAsJsonAsync($"/api/trips/{t.Id}", new TripInput(t.Name, true, 2, 0, StartDate: new(2027, 1, 2), EndDate: new(2027, 1, 5))).Ok<TripDetails>();
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/api/trips/{t.Id}/tickets/{id}")).StatusCode);
        await c.PostAsync($"/api/trips/{t.Id}/tickets?title=Bilet", File(Pdf)).Fails(HttpStatusCode.BadRequest);

        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<Db>();
        Assert.True(await TicketEndpoints.Cleanup(db) >= 1);
        Assert.False(await db.TicketFiles.AnyAsync(x => x.Id == id));
    }
}
