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
        // Bez kwoty w zł nie da się oznaczyć wpłaty na koszt w euro.
        Assert.Contains("ile pobrało z karty", await c.PostAsJsonAsync(Url(t, cost), new PaymentInput(408.60m, Day)).Invalid("amountPln"));
        await c.PostAsJsonAsync(Url(t, cost), new PaymentInput(408.60m, Day, AmountPln: 0)).Invalid("amountPln");
        await c.PostAsJsonAsync(Url(t, cost), new PaymentInput(408.60m, Day, AmountPln: 1777.411m)).Invalid("amountPln");

        var d = await c.PostAsJsonAsync(Url(t, cost), new PaymentInput(408.60m, Day, AmountPln: 1777.41m)).Ok<TripDetails>();
        var k = d.Costs.Single();
        Assert.Equal((1362m, 408.60m, 953.40m, 1777.41m, 4051.95m), (k.Total, k.Paid, k.Remaining, k.PaidPln, k.RemainingPln));
        Assert.Equal((1777.41m, 4051.95m), (d.Summary.CostsPaid, d.Summary.CostsToPay));
        Assert.Equal(1777.41m, k.Payments.Single().AmountPln);

        await c.PostAsJsonAsync(Url(t, cost, "/rest"), new PayRestInput(Day.AddDays(20))).Invalid("amountPln");
        d = await c.PostAsJsonAsync(Url(t, cost, "/rest"), new PayRestInput(Day.AddDays(20), AmountPln: 4100)).Ok<TripDetails>();
        k = d.Costs.Single();
        Assert.Equal([408.60m, 953.40m], k.Payments.Select(p => p.Amount));
        Assert.Equal(5877.41m, d.Summary.TotalCost);                     // tylko złotówki z karty, bez kursu
        Assert.Equal(Day.AddDays(20), k.Payments.Last().PaidOn);
        Assert.Equal((0m, 0m), (k.Remaining, d.Summary.CostsToPay));
        Assert.Equal(d.Summary.TotalCost, d.Summary.CostsPaid);

        // Poprawka kwoty w zł (np. po wyciągu z banku) przy zmianie wpłaty.
        var first = k.Payments.First();
        d = await c.PutAsJsonAsync(Url(t, cost, $"/{first.Id}"), new PaymentDateInput(Day, 1800)).Ok<TripDetails>();
        Assert.Equal(5900m, d.Summary.TotalCost);
        await c.PutAsJsonAsync(Url(t, cost, $"/{first.Id}"), new PaymentDateInput(Day, -1)).Invalid("amountPln");
    }

    [Fact]
    public async Task Pln_cost_payment_needs_no_extra_amount()
    {
        var t = await c.CreateTrip(organized: false, payers: 1, organizers: 0);
        var d = await c.AddCost(t.Id, 456);
        var cost = d.Costs.Single().Id;
        d = await c.PostAsJsonAsync(Url(t, cost), new PaymentInput(200, Day)).Ok<TripDetails>();
        d = await c.PostAsJsonAsync(Url(t, cost, "/rest"), new PayRestInput(Day)).Ok<TripDetails>();
        Assert.Equal((456m, 456m), (d.Summary.CostsPaid, d.Summary.TotalCost));
        Assert.All(d.Costs.Single().Payments, p => Assert.Null(p.AmountPln));
    }

    [Fact]
    public async Task Pay_rest_of_unpaid_cost_pays_everything()
    {
        var (t, cost) = await FamilyTripWithHotel();
        var d = await c.PostAsJsonAsync(Url(t, cost, "/rest"), new PayRestInput(Day, AmountPln: 5900)).Ok<TripDetails>();
        Assert.Equal(1362m, d.Costs.Single().Payments.Single().Amount);
        Assert.Equal("Ten koszt jest już opłacony w całości.",
            await c.PostAsJsonAsync(Url(t, cost, "/rest"), new PayRestInput(Day, AmountPln: 1)).Invalid("paidOn"));
        await c.PostAsJsonAsync(Url(t, cost), new PaymentInput(1, Day, AmountPln: 4)).Invalid("amount");
    }

    [Fact]
    public async Task Payment_validation()
    {
        var (t, cost) = await FamilyTripWithHotel();
        await c.PostAsJsonAsync(Url(t, cost), new PaymentInput(0, Day, AmountPln: 1)).Invalid("amount");
        Assert.Equal("Kwota większa niż zostało do zapłaty (1 362,00 €).",
            (await c.PostAsJsonAsync(Url(t, cost), new PaymentInput(2000, Day, AmountPln: 8700)).Invalid("amount")).Replace(' ', ' '));
        await c.PostAsJsonAsync(Url(t, Guid.NewGuid()), new PaymentInput(10, Day)).Fails(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Delete_payment_and_retry_does_not_duplicate()
    {
        var (t, cost) = await FamilyTripWithHotel();
        var input = new PaymentInput(100, Day, Guid.NewGuid(), 430);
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
        await c.PostAsJsonAsync(Url(t, cost), new PaymentInput(100, Day, AmountPln: 430)).Ok<TripDetails>();
        var d = await c.DeleteAsync($"/api/trips/{t.Id}/costs/{cost}").Ok<TripDetails>();
        Assert.Empty(d.Costs);
        Assert.Equal(0m, d.Summary.CostsPaid);
    }
}
