using System.Net.Http.Json;
using Api.Endpoints;
using Xunit;

namespace Tests.Api;

[Collection("api")]
public class RateApiTests(ApiFactory api)
{
    readonly HttpClient c = api.CreateClient();

    static CostInput Cost(decimal amount, string currency, bool perPerson = false) =>
        new(ApiClient.Lodging, "Hotel", amount, false, perPerson, Currency: currency);

    [Fact]
    public async Task Cost_in_new_currency_fetches_nbp_rate_automatically()
    {
        var t = await c.CreateTrip(organized: false, payers: 6, organizers: 0);
        var d = await c.PostAsJsonAsync($"/api/trips/{t.Id}/costs", Cost(1250, "dkk", perPerson: true)).Ok<TripDetails>();
        var cost = d.Costs.Single();
        Assert.Equal(("DKK", 714.00m, 4284.00m), (cost.Currency, cost.UnitPln, cost.TotalPln));
        var rate = d.Rates.Single();
        Assert.Equal(("DKK", 0.5712m, (DateOnly?)FakeNbpRates.TableDate, true), (rate.Code, rate.Rate, rate.NbpDate, rate.InUse));
        Assert.Empty(d.MissingRates);
    }

    [Fact]
    public async Task Old_in_eur_flag_still_works()
    {
        var t = await c.CreateTrip(organized: false, payers: 1, organizers: 0);
        var d = await c.AddCost(t.Id, 100, inEur: true);
        Assert.Equal(("EUR", 430m), (d.Costs.Single().Currency, d.Costs.Single().TotalPln));
    }

    [Fact]
    public async Task Nbp_failure_and_unknown_currency_are_validation_errors()
    {
        var t = await c.CreateTrip();
        var msg = await c.PostAsJsonAsync($"/api/trips/{t.Id}/costs", Cost(100, "CLP")).Invalid("currency");
        Assert.Contains("wpisz kurs", msg);
        await c.PostAsJsonAsync($"/api/trips/{t.Id}/costs", Cost(100, "XYZ")).Invalid("currency");

        // Z kursem wpisanym ręcznie koszt w CLP się zapisze.
        await c.PutAsJsonAsync($"/api/trips/{t.Id}/rates/CLP", new RateInput(0.004321m)).Ok<TripDetails>();
        var d = await c.PostAsJsonAsync($"/api/trips/{t.Id}/costs", Cost(100000, "CLP")).Ok<TripDetails>();
        Assert.Equal(432.10m, d.Costs.Single().TotalPln);
    }

    [Fact]
    public async Task Manual_rate_then_nbp_refresh_and_delete_rules()
    {
        var t = await c.CreateTrip(organized: false, payers: 1, organizers: 0);
        await c.PostAsJsonAsync($"/api/trips/{t.Id}/costs", Cost(100, "EUR")).Ok<TripDetails>();
        var d = await c.PutAsJsonAsync($"/api/trips/{t.Id}/rates/eur", new RateInput(4.5m)).Ok<TripDetails>();
        Assert.Equal((4.5m, (DateOnly?)null), (d.Rates.Single().Rate, d.Rates.Single().NbpDate));
        Assert.Equal(450, d.Summary.TotalCost);

        d = await c.PostAsJsonAsync($"/api/trips/{t.Id}/rates/nbp", new NbpRefreshInput()).Ok<TripDetails>();
        Assert.Equal(4.30m, d.Rates.Single().Rate);

        d = await c.PostAsJsonAsync($"/api/trips/{t.Id}/rates/nbp", new NbpRefreshInput(["USD"])).Ok<TripDetails>();
        Assert.Equal(["EUR", "USD"], d.Rates.Select(r => r.Code));

        await c.DeleteAsync($"/api/trips/{t.Id}/rates/EUR").Invalid("code");      // używana w kosztach
        d = await c.DeleteAsync($"/api/trips/{t.Id}/rates/USD").Ok<TripDetails>();
        Assert.Equal(["EUR"], d.Rates.Select(r => r.Code));

        await c.PutAsJsonAsync($"/api/trips/{t.Id}/rates/EUR", new RateInput(0)).Invalid("rate");
        await c.PutAsJsonAsync($"/api/trips/{t.Id}/rates/EUR", new RateInput(4.1234567m)).Invalid("rate");
        await c.PutAsJsonAsync($"/api/trips/{t.Id}/rates/XYZ", new RateInput(1)).Invalid("code");
    }

    [Fact]
    public async Task Currencies_list_comes_with_trip()
    {
        var t = await c.CreateTrip();
        Assert.Contains(t.Currencies, x => x.Code == "DKK" && x.Popular);
        Assert.Equal("PLN", t.Currencies.First().Code);
    }
}
