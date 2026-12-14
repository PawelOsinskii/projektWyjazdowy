using System.Net.Http.Json;
using System.Text.Json;
using Api.Endpoints;
using Xunit;

namespace Tests.Api;

[Collection("api")]
public class TripImportApiTests(ApiFactory api)
{
    readonly HttpClient c = api.CreateClient();

    [Fact]
    public async Task Prompt_and_preview_match_people_base_and_existing_flights()
    {
        var last = "Importowany" + Guid.NewGuid().ToString("N")[..6];
        var person = (await c.PostAsJsonAsync("/api/people", new PersonInput("Ola", last, null, null, "", "", [])).Ok<List<PersonDto>>())
            .Single(p => p.LastName == last);
        var t = await c.CreateTrip();
        t = await c.PostAsJsonAsync($"/api/trips/{t.Id}/flights",
            new FlightInput("LO573", "LOT", "WAW", "Warszawa", "BEG", "Belgrad", new(2027, 6, 16), new(14, 55), null, null)).Ok<TripDetails>();

        var prompt = await c.PostAsync($"/api/trips/{t.Id}/import/prompt", null).Ok<MessageDto>();
        Assert.Contains("lot LO573 2027-06-16", prompt.Text);

        var text = $$"""
            ```json
            { "flights": [ { "number": "LO573", "date": "2027-06-16" }, { "number": "LO572", "date": "2027-06-20" } ],
              "participants": [ { "name": "Ola {{last}}", "flights": "all" } ] }
            ```
            """;
        var raw = await c.PostAsJsonAsync($"/api/trips/{t.Id}/import/preview", new TripImportInput(text)).Ok<JsonElement>();
        var flights = raw.GetProperty("flights");
        Assert.True(flights[0].GetProperty("exists").GetBoolean());
        Assert.False(flights[1].GetProperty("exists").GetBoolean());
        var p = raw.GetProperty("participants")[0];
        Assert.Equal(person.Id, p.GetProperty("personId").GetGuid());
        var refs = p.GetProperty("flights").EnumerateArray().ToList();
        Assert.Equal(t.Flights.Single().Id, refs[0].GetProperty("existingId").GetGuid());
        Assert.Equal(1, refs[1].GetProperty("index").GetInt32());

        await c.PostAsJsonAsync($"/api/trips/{t.Id}/import/preview", new TripImportInput(" ")).Invalid("text");
    }
}
