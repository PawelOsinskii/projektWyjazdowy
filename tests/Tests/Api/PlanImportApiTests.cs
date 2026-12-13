using System.Net.Http.Json;
using Api.Endpoints;
using Xunit;

namespace Tests.Api;

[Collection("api")]
public class PlanImportApiTests(ApiFactory api)
{
    readonly HttpClient c = api.CreateClient();

    async Task<TripDetails> Trip()
    {
        var t = await c.CreateTrip(organized: false, payers: 2, organizers: 0, name: "Zell");
        await c.AddCost(t.Id, 4321);
        await c.PostAsJsonAsync($"/api/trips/{t.Id}/plan", new PlanItemInput(null, null, "Stary pomysł", null, null, null, null, null, null, null, null))
            .Ok<TripDetails>();
        return await c.PostAsJsonAsync($"/api/trips/{t.Id}/hotels",
            new HotelInput("Hotel Alpenhof", "Dorfstraße 1", "Zell am See", new DateOnly(2027, 2, 12), new DateOnly(2027, 2, 14), 47.3239, 12.7962, null))
            .Ok<TripDetails>();
    }

    const string Answer = """
        Proponuję tak:
        ```json
        { "days": [ { "date": "2027-02-13", "items": [
            { "time": "10:00", "title": "Śniadanie w hotelu", "kind": "food", "place": "Hotel Alpenhof" },
            { "time": "12:00", "title": "Gdzieś", "place": "Nieznane miejsce" } ] } ],
          "ideas": [ { "title": "Termy", "kind": "activity" } ] }
        ```
        """;

    [Fact]
    public async Task Prompt_contains_trip_data_without_costs()
    {
        var t = await Trip();
        var p = (await c.PostAsJsonAsync($"/api/trips/{t.Id}/plan/prompt", new PlanPromptInput("bez muzeów")).Ok<MessageDto>()).Text;
        Assert.Contains("Hotel Alpenhof", p);
        Assert.Contains("bez muzeów", p);
        Assert.Contains("Stary pomysł", p);
        Assert.DoesNotContain("4321", p);
    }

    [Fact]
    public async Task Preview_shows_items_and_does_not_save()
    {
        var t = await Trip();
        var r = await c.PostAsJsonAsync($"/api/trips/{t.Id}/plan/import/preview", new PlanImportInput(Answer)).Ok<ImportPreviewDto>();
        Assert.Equal(["Śniadanie w hotelu", "Gdzieś", "Termy"], r.Items.Select(i => i.Title));
        Assert.Equal("food", r.Items.First().Kind);
        Assert.Single((await c.GetFromJsonAsync<TripDetails>($"/api/trips/{t.Id}"))!.PlanItems);
    }

    [Fact]
    public async Task Import_adds_with_pins_and_replace_removes_old_plan()
    {
        var t = await Trip();
        var done = await c.PostAsJsonAsync($"/api/trips/{t.Id}/plan/import", new PlanImportInput(Answer)).Ok<ImportDoneDto>();
        Assert.Equal((3, 1), (done.Added, done.Pinned));
        Assert.Contains(done.Warnings, w => w.Contains("Bez pinezki: 1"));
        Assert.Equal(4, done.Trip.PlanItems.Count());
        var breakfast = done.Trip.PlanItems.Single(i => i.Title == "Śniadanie w hotelu");
        Assert.Equal((47.3239512, 12.7962501), (breakfast.Latitude!.Value, breakfast.Longitude!.Value));

        var replaced = await c.PostAsJsonAsync($"/api/trips/{t.Id}/plan/import", new PlanImportInput(Answer, Replace: true, Pins: false))
            .Ok<ImportDoneDto>();
        Assert.Equal(["Gdzieś", "Śniadanie w hotelu", "Termy"], replaced.Trip.PlanItems.Select(i => i.Title).Order());
        Assert.Equal(0, replaced.Pinned);
    }

    [Fact]
    public async Task Import_validation()
    {
        var t = await Trip();
        await c.PostAsJsonAsync($"/api/trips/{t.Id}/plan/import", new PlanImportInput(" ")).Invalid("text");
        var msg = await c.PostAsJsonAsync($"/api/trips/{t.Id}/plan/import", new PlanImportInput("brak planu")).Invalid("text");
        Assert.Contains("JSON", msg);
    }
}
