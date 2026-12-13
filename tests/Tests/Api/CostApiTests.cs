using System.Net;
using System.Net.Http.Json;
using Api.Endpoints;
using Xunit;

namespace Tests.Api;

[Collection("api")]
public class CostApiTests(ApiFactory api)
{
    readonly HttpClient c = api.CreateClient();

    [Fact]
    public async Task Add_eur_per_person_cost_returns_converted_totals()
    {
        var t = await c.CreateTrip(payers: 8, organizers: 2);
        var d = await c.AddCost(t.Id, 100, ApiClient.Flights, "Lot dla Andrzeja", inEur: true, perPerson: true);
        var cost = d.Costs.Single();
        Assert.Equal("Lot dla Andrzeja", cost.Name);
        Assert.Equal("Loty", cost.CategoryName);
        Assert.Equal(430, cost.UnitPln);
        Assert.Equal(10, cost.Multiplier);
        Assert.Equal(4300, cost.TotalPln);
        Assert.Equal(4300, d.Summary.TotalCost);
    }

    [Fact]
    public async Task Empty_name_defaults_to_category_name()
    {
        var t = await c.CreateTrip();
        var d = await c.AddCost(t.Id, 500, ApiClient.Lodging, "  ");
        Assert.Equal("Nocleg", d.Costs.Single().Name);
    }

    [Fact]
    public async Task Edit_cost()
    {
        var t = await c.CreateTrip();
        var id = (await c.AddCost(t.Id, 100)).Costs.Single().Id;
        var d = await c.PutAsJsonAsync($"/api/trips/{t.Id}/costs/{id}",
            new CostInput(ApiClient.Lodging, "Hotel", 1200.50m, false, false)).Ok<TripDetails>();
        var cost = d.Costs.Single();
        Assert.Equal(("Hotel", "Nocleg", 1200.50m), (cost.Name, cost.CategoryName, cost.TotalPln));
    }

    [Fact]
    public async Task Delete_cost()
    {
        var t = await c.CreateTrip();
        await c.AddCost(t.Id, 100, name: "Zostaje");
        var id = (await c.AddCost(t.Id, 200, name: "Do usunięcia")).Costs.Single(x => x.Name == "Do usunięcia").Id;
        var d = await c.DeleteAsync($"/api/trips/{t.Id}/costs/{id}").Ok<TripDetails>();
        Assert.Equal("Zostaje", d.Costs.Single().Name);
        Assert.Equal(100, d.Summary.TotalCost);
        Assert.Equal(HttpStatusCode.NotFound, (await c.DeleteAsync($"/api/trips/{t.Id}/costs/{id}")).StatusCode);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    [InlineData(10.005)]
    public async Task Amount_must_be_positive_with_two_decimals(decimal amount)
    {
        var t = await c.CreateTrip();
        await c.PostAsJsonAsync($"/api/trips/{t.Id}/costs", new CostInput(ApiClient.Other, "x", amount, false, false)).Invalid("amount");
    }

    [Fact]
    public async Task Unknown_category_is_rejected()
    {
        var t = await c.CreateTrip();
        var message = await c.PostAsJsonAsync($"/api/trips/{t.Id}/costs", new CostInput(Guid.NewGuid(), "x", 10, false, false)).Invalid("categoryId");
        Assert.Equal("Wybierz rodzaj kosztu.", message);
    }

    [Fact]
    public async Task Cost_for_unknown_trip_is_404() =>
        await c.PostAsJsonAsync($"/api/trips/{Guid.NewGuid()}/costs", new CostInput(ApiClient.Other, "x", 10, false, false))
            .Fails(HttpStatusCode.NotFound);

    [Fact]
    public async Task Costs_are_sorted_by_category()
    {
        var t = await c.CreateTrip();
        await c.AddCost(t.Id, 1, ApiClient.Other, "Różne");
        await c.AddCost(t.Id, 1, ApiClient.Lodging, "Hotel");
        var d = await c.AddCost(t.Id, 1, ApiClient.Flights, "Lot");
        Assert.Equal(["Loty", "Nocleg", "Inne"], d.Costs.Select(x => x.CategoryName));
    }
}
