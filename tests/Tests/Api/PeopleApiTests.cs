using System.Net.Http.Json;
using Api.Endpoints;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Tests.Api;

[Collection("api")]
public class PeopleApiTests(ApiFactory api)
{
    readonly HttpClient c = api.CreateClient();
    static string Unique(string name) => $"{name} {Guid.NewGuid().ToString()[..6]}";

    static PersonInput Person(string first, string last, string? pesel = null, params DocumentInput[] docs) =>
        new(first, last, null, pesel, "+48 600 000 000", "", docs);

    async Task<PersonDto> Add(PersonInput p)
    {
        var id = Guid.NewGuid();
        var list = await c.PostAsJsonAsync("/api/people", p with { Id = id }).Ok<List<PersonDto>>();
        return list.Single(x => x.Id == id);
    }

    [Fact]
    public async Task Person_with_pesel_and_documents_hides_sensitive_data_and_encrypts_it()
    {
        var last = Unique("Nowak");
        var p = await Add(Person("Mariusz", last, "44051401359",
            new DocumentInput(null, "idCard", "abc123456", new(2030, 1, 1)), new DocumentInput(null, "passport", "EA1234567", null)));
        Assert.True(p.HasPesel);
        Assert.Equal(new DateOnly(1944, 5, 14), p.BirthDate);                 // z PESEL-u
        Assert.Equal(["idCard", "passport"], p.Documents.Select(d => d.Kind));

        // Lista nie zawiera PESEL-u ani numerów – są tylko w /secret.
        var raw = await c.GetStringAsync("/api/people");
        Assert.DoesNotContain("44051401359", raw);
        Assert.DoesNotContain("ABC123456", raw);
        var secret = await c.GetFromJsonAsync<PersonSecretDto>($"/api/people/{p.Id}/secret");
        Assert.Equal("44051401359", secret!.Pesel);
        Assert.Contains(secret.Documents, d => d.Number == "ABC123456");

        // W bazie zaszyfrowane.
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<global::Api.Data.Db>();
        var stored = await db.Database.SqlQueryRaw<string>("""SELECT "Pesel" AS "Value" FROM "People" WHERE "Id" = {0}""", p.Id).SingleAsync();
        Assert.StartsWith("v1:", stored);
        Assert.DoesNotContain("44051401359", stored);

        // Edycja bez odsłaniania (null) zostawia PESEL i numery.
        var docs = p.Documents.Select(d => new DocumentInput(d.Id, d.Kind, null, d.ExpiresOn)).ToArray();
        await c.PutAsJsonAsync($"/api/people/{p.Id}", new PersonInput("Mariusz", last, null, null, "", "notatka", docs)).Ok<List<PersonDto>>();
        secret = await c.GetFromJsonAsync<PersonSecretDto>($"/api/people/{p.Id}/secret");
        Assert.Equal("44051401359", secret!.Pesel);
        Assert.Equal(2, secret.Documents.Count(d => d.Number.Length > 0));
    }

    [Fact]
    public async Task Validation()
    {
        await c.PostAsJsonAsync("/api/people", Person("", "X")).Invalid("firstName");
        await c.PostAsJsonAsync("/api/people", Person("Jan", "X", "44051401358")).Invalid("pesel");
        await c.PostAsJsonAsync("/api/people", new PersonInput("Jan", "X", new(1950, 1, 1), "44051401359", null, null, null)).Invalid("birthDate");
        await c.PostAsJsonAsync("/api/people", Person("Jan", "X", null, new DocumentInput(null, "prawo jazdy", "1", null))).Invalid("documents");
    }

    [Fact]
    public async Task Participant_from_base_name_change_and_delete_rules()
    {
        var last = Unique("Wójcik");
        var person = await Add(Person("Krzysztof", last));
        var t = await c.CreateTrip(price: 2000);
        var d = await c.PostAsJsonAsync($"/api/trips/{t.Id}/participants", new ParticipantInput(null, null, PersonId: person.Id)).Ok<TripDetails>();
        var part = d.Participants.Single();
        Assert.Equal(($"Krzysztof {last}", (Guid?)person.Id), (part.FullName, part.PersonId));
        Assert.Equal(["brak dokumentu"], part.CheckIn);
        await c.PostAsJsonAsync($"/api/trips/{t.Id}/participants", new ParticipantInput(null, null, PersonId: person.Id)).Invalid("fullName");

        // Wpisane to samo imię i nazwisko = ta sama osoba; nowe = nowa osoba w bazie.
        await c.PostAsJsonAsync($"/api/trips/{t.Id}/participants", new ParticipantInput($" krzysztof  {last.ToUpper()} ", null)).Invalid("fullName");
        var newName = Unique("Mati");
        d = await c.PostAsJsonAsync($"/api/trips/{t.Id}/participants", new ParticipantInput(newName, null)).Ok<TripDetails>();
        var people = await c.GetFromJsonAsync<List<PersonDto>>("/api/people");
        var mati = people!.Single(x => x.FullName == newName);
        Assert.Equal(t.Id, mati.Trips.Single().Id);

        // Zmiana nazwiska osoby zmienia je na wyjeździe.
        await c.PutAsJsonAsync($"/api/people/{person.Id}", Person("Krzysiek", last)).Ok<List<PersonDto>>();
        d = (await c.GetFromJsonAsync<TripDetails>($"/api/trips/{t.Id}"))!;
        Assert.Contains(d.Participants, x => x.FullName == $"Krzysiek {last}");

        // Osoby na wyjeździe nie da się usunąć; po usunięciu z wyjazdu – tak.
        Assert.Contains(t.Name, await c.DeleteAsync($"/api/people/{person.Id}").Invalid("id"));
        await c.DeleteAsync($"/api/trips/{t.Id}/participants/{part.Id}").Ok<TripDetails>();
        var after = await c.DeleteAsync($"/api/people/{person.Id}").Ok<List<PersonDto>>();
        Assert.DoesNotContain(after, x => x.Id == person.Id);
    }

    [Fact]
    public async Task Check_in_warning_for_document_expiring_before_return()
    {
        var p = await Add(Person("Anna", Unique("Lis"), null, new DocumentInput(null, "idCard", "X1", new(2027, 2, 1))));
        var t = await c.CreateTrip();
        await c.PutAsJsonAsync($"/api/trips/{t.Id}", new TripInput(t.Name, true, 8, 2, StartDate: new(2027, 2, 10), EndDate: new(2027, 2, 15))).Ok<TripDetails>();
        var d = await c.PostAsJsonAsync($"/api/trips/{t.Id}/participants", new ParticipantInput(null, null, PersonId: p.Id)).Ok<TripDetails>();
        Assert.Equal(["dowód osobisty ważny tylko do 01.02.2027"], d.Participants.Single().CheckIn);
    }
}
