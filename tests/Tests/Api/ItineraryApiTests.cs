using System.Net;
using System.Net.Http.Json;
using Api.Endpoints;
using Xunit;

namespace Tests.Api;

[Collection("api")]
public class ItineraryApiTests(ApiFactory api)
{
    readonly HttpClient c = api.CreateClient();
    static readonly DateOnly D1 = new(2027, 2, 12), D2 = new(2027, 2, 13);

    static PlanItemInput Item(string title = "Twierdza", DateOnly? date = null, TimeOnly? time = null, string? kind = "sightseeing") =>
        new(date, time, title, "Opis", kind, 90, "Festung Hohensalzburg", "Mönchsberg 34, Salzburg", 47.795, 13.047, null);

    Task<TripDetails> Add(Guid tripId, PlanItemInput i) => c.PostAsJsonAsync($"/api/trips/{tripId}/plan", i).Ok<TripDetails>();

    [Fact]
    public async Task Trip_dates_give_days_and_are_validated()
    {
        var t = await c.CreateTrip(organized: false);
        var input = new TripInput(t.Name, false, 4, 0, StartDate: D1, EndDate: D2);
        var d = await c.PutAsJsonAsync($"/api/trips/{t.Id}", input).Ok<TripDetails>();
        Assert.Equal((D1, D2), (d.StartDate, d.EndDate));
        Assert.Equal([D1, D2], d.Days);
        Assert.Equal("Koniec wyjazdu nie może być przed początkiem.",
            await c.PutAsJsonAsync($"/api/trips/{t.Id}", input with { StartDate = D2, EndDate = D1 }).Invalid("endDate"));
        await c.PutAsJsonAsync($"/api/trips/{t.Id}", input with { EndDate = D1.AddDays(200) }).Invalid("endDate");
    }

    [Fact]
    public async Task Suggested_dates_come_from_flights()
    {
        var t = await c.CreateTrip();
        var d = await c.PostAsJsonAsync($"/api/trips/{t.Id}/flights",
            new FlightInput("LO 351", "LOT", "WAW", "Warszawa", "SZG", "Salzburg", D1, new(9, 40), null, null)).Ok<TripDetails>();
        Assert.Equal((D1, D1), (d.SuggestedStart, d.SuggestedEnd));
        Assert.Null(d.StartDate);
        Assert.Equal([D1], d.Days);
    }

    [Fact]
    public async Task Add_item_returns_details_with_maps_link()
    {
        var t = await c.CreateTrip(organized: false);
        var d = await Add(t.Id, Item(date: D1, time: new(10, 0)));
        var i = d.PlanItems.Single();
        Assert.Equal(("Twierdza", "sightseeing", 90, D1), (i.Title, i.Kind, i.DurationMinutes, i.Date));
        Assert.Equal("https://www.google.com/maps/search/?api=1&query=47.795%2C13.047", i.MapsLink);
        Assert.Contains(D1, d.Days);
    }

    [Fact]
    public async Task Items_are_ordered_by_time_and_ideas_have_no_day()
    {
        var t = await c.CreateTrip();
        await Add(t.Id, Item("Kolacja", D1, new(19, 0), "food"));
        await Add(t.Id, Item("Śniadanie", D1, new(8, 0), "food"));
        var d = await Add(t.Id, Item("Pomysł", kind: null));
        Assert.Equal(["Śniadanie", "Kolacja", "Pomysł"], d.PlanItems.Select(i => i.Title));
        Assert.Null(d.PlanItems.Last().Date);
        Assert.Equal("sightseeing", d.PlanItems.Last().Kind);
    }

    [Fact]
    public async Task Edit_moves_item_to_another_day_and_delete_removes_it()
    {
        var t = await c.CreateTrip();
        var id = (await Add(t.Id, Item("Pomysł"))).PlanItems.Single().Id;
        var d = await c.PutAsJsonAsync($"/api/trips/{t.Id}/plan/{id}", Item("Pomysł", D2, kind: "activity")).Ok<TripDetails>();
        Assert.Equal((D2, "activity"), (d.PlanItems.Single().Date, d.PlanItems.Single().Kind));
        d = await c.DeleteAsync($"/api/trips/{t.Id}/plan/{id}").Ok<TripDetails>();
        Assert.Empty(d.PlanItems);
        await c.DeleteAsync($"/api/trips/{t.Id}/plan/{id}").Fails(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Move_up_and_down()
    {
        var t = await c.CreateTrip();
        await Add(t.Id, Item("A", D1));
        await Add(t.Id, Item("B", D1));
        var d = await Add(t.Id, Item("C", D1));
        var c3 = d.PlanItems.Single(i => i.Title == "C").Id;
        d = await c.PostAsJsonAsync($"/api/trips/{t.Id}/plan/{c3}/move", new MoveInput(-1)).Ok<TripDetails>();
        Assert.Equal(["A", "C", "B"], d.PlanItems.Select(i => i.Title));
        d = await c.PostAsJsonAsync($"/api/trips/{t.Id}/plan/{c3}/move", new MoveInput(-1)).Ok<TripDetails>();
        d = await c.PostAsJsonAsync($"/api/trips/{t.Id}/plan/{c3}/move", new MoveInput(-1)).Ok<TripDetails>();
        Assert.Equal(["C", "A", "B"], d.PlanItems.Select(i => i.Title));
    }

    [Fact]
    public async Task Item_validation()
    {
        var t = await c.CreateTrip();
        var url = $"/api/trips/{t.Id}/plan";
        await c.PostAsJsonAsync(url, Item(" ")).Invalid("title");
        Assert.Equal("Nieznany rodzaj punktu.", await c.PostAsJsonAsync(url, Item(kind: "zakupy")).Invalid("kind"));
        await c.PostAsJsonAsync(url, Item(kind: "1")).Invalid("kind");
        await c.PostAsJsonAsync(url, Item() with { DurationMinutes = 0 }).Invalid("durationMinutes");
        await c.PostAsJsonAsync(url, Item() with { Longitude = null }).Invalid("latitude");
        await c.PostAsJsonAsync(url, Item() with { Link = "javascript:alert(1)" }).Invalid("link");
        await c.PostAsJsonAsync($"/api/trips/{Guid.NewGuid()}/plan", Item()).Fails(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Retried_post_does_not_duplicate_item()
    {
        var t = await c.CreateTrip();
        var input = Item() with { Id = Guid.NewGuid() };
        await Add(t.Id, input);
        var d = await Add(t.Id, input);
        Assert.Single(d.PlanItems);
    }

    [Fact]
    public async Task Deleting_trip_deletes_plan()
    {
        var t = await c.CreateTrip();
        await Add(t.Id, Item());
        await c.DeleteAsync($"/api/trips/{t.Id}");
        await c.GetAsync($"/api/trips/{t.Id}").Fails(HttpStatusCode.NotFound);
    }
}
