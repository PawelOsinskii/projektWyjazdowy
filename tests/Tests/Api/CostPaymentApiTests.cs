using System.Net;
using System.Net.Http.Json;
using Api.Endpoints;
using Xunit;

namespace Tests.Api;

[Collection("api")]
public class CostPaymentApiTests(ApiFactory api)
{
    readonly HttpClient c = api.CreateClient();
    static readonly DateOnly Day = new(2027, 1, 10);

    async Task<(TripDetails Trip, Guid CostId)> FamilyTripWithHotel()
    {
        var t = await c.CreateTrip(organized: false, payers: 3, organizers: 0);
        t = await c.PutAsJsonAsync($"/api/trips/{t.Id}", new TripInput(t.Name, false, 3, 0, EurRate: 4.25m)).Ok<TripDetails>();
        var d = await c.AddCost(t.Id, 1362, ApiClient.Lodging, "Hotel Bonapace", inEur: true);
        return (d, d.Costs.Single().Id);
    }

    string Url(TripDetails t, Guid cost, string rest = "") => $"/api/trips/{t.Id}/costs/{cost}/payments{rest}";

    [Fact]
    public async Task Partial_payment_then_pay_the_rest()
    {
        var (t, cost) = await FamilyTripWithHotel();
        var d = await c.PostAsJsonAsync(Url(t, cost), new PaymentInput(408.60m, Day)).Ok<TripDetails>();
        var k = d.Costs.Single();
        Assert.Equal((1362m, 408.60m, 953.40m, 1736.55m, 4051.95m), (k.Total, k.Paid, k.Remaining, k.PaidPln, k.RemainingPln));
        Assert.Equal((1736.55m, 4051.95m), (d.Summary.CostsPaid, d.Summary.CostsToPay));

        d = await c.PostAsJsonAsync(Url(t, cost, "/rest"), new PayRestInput(Day.AddDays(20))).Ok<TripDetails>();
        k = d.Costs.Single();
        Assert.Equal([408.60m, 953.40m], k.Payments.Select(p => p.Amount));
        Assert.Equal(Day.AddDays(20), k.Payments.Last().PaidOn);
        Assert.Equal((0m, 0m), (k.Remaining, d.Summary.CostsToPay));
        Assert.Equal(d.Summary.TotalCost, d.Summary.CostsPaid);
    }

    [Fact]
    public async Task Pay_rest_of_unpaid_cost_pays_everything()
    {
        var (t, cost) = await FamilyTripWithHotel();
        var d = await c.PostAsJsonAsync(Url(t, cost, "/rest"), new PayRestInput(Day)).Ok<TripDetails>();
        Assert.Equal(1362m, d.Costs.Single().Payments.Single().Amount);
        Assert.Equal("Ten koszt jest już opłacony w całości.",
            await c.PostAsJsonAsync(Url(t, cost, "/rest"), new PayRestInput(Day)).Invalid("paidOn"));
        await c.PostAsJsonAsync(Url(t, cost), new PaymentInput(1, Day)).Invalid("amount");
    }

    [Fact]
    public async Task Payment_validation()
    {
        var (t, cost) = await FamilyTripWithHotel();
        await c.PostAsJsonAsync(Url(t, cost), new PaymentInput(0, Day)).Invalid("amount");
        Assert.Equal("Kwota większa niż zostało do zapłaty (1 362,00 €).",
            (await c.PostAsJsonAsync(Url(t, cost), new PaymentInput(2000, Day)).Invalid("amount")).Replace(' ', ' '));
        await c.PostAsJsonAsync(Url(t, Guid.NewGuid()), new PaymentInput(10, Day)).Fails(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Delete_payment_and_retry_does_not_duplicate()
    {
        var (t, cost) = await FamilyTripWithHotel();
        var input = new PaymentInput(100, Day, Guid.NewGuid());
        await c.PostAsJsonAsync(Url(t, cost), input).Ok<TripDetails>();
        var d = await c.PostAsJsonAsync(Url(t, cost), input).Ok<TripDetails>();
        var payment = Assert.Single(d.Costs.Single().Payments);
        d = await c.DeleteAsync(Url(t, cost, $"/{payment.Id}")).Ok<TripDetails>();
        Assert.Empty(d.Costs.Single().Payments);
        await c.DeleteAsync(Url(t, cost, $"/{payment.Id}")).Fails(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Deleting_cost_deletes_its_payments()
    {
        var (t, cost) = await FamilyTripWithHotel();
        await c.PostAsJsonAsync(Url(t, cost), new PaymentInput(100, Day)).Ok<TripDetails>();
        var d = await c.DeleteAsync($"/api/trips/{t.Id}/costs/{cost}").Ok<TripDetails>();
        Assert.Empty(d.Costs);
        Assert.Equal(0m, d.Summary.CostsPaid);
    }
}
