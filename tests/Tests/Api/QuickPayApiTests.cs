using System.Net;
using System.Net.Http.Json;
using Api.Endpoints;
using Xunit;

namespace Tests.Api;

/// <summary>„Opłacone” z listy (dziś, na całą resztę) i późniejsza zmiana daty wpłaty.</summary>
[Collection("api")]
public class QuickPayApiTests(ApiFactory api)
{
    readonly HttpClient c = api.CreateClient();

    [Fact]
    public async Task Participant_paid_in_full_from_list_gets_today_and_date_can_be_changed()
    {
        var t = await c.CreateTrip(price: 700);
        var id = (await c.AddParticipant(t.Id, "Jan")).Participants.Single().Id;
        await c.AddPayment(t.Id, id, 200, new DateOnly(2026, 11, 1));

        var d = await c.PostAsJsonAsync($"/api/trips/{t.Id}/participants/{id}/payments/rest", new PayRestInput(null)).Ok<TripDetails>();
        var p = d.Participants.Single();
        Assert.Equal((700m, 0m), (p.Paid, p.Remaining));
        var rest = p.Payments.Single(x => x.Amount == 500);
        Assert.Equal(ApiFactory.Today, rest.PaidOn);

        d = await c.PutAsJsonAsync($"/api/trips/{t.Id}/participants/{id}/payments/{rest.Id}", new PaymentDateInput(new DateOnly(2027, 1, 5))).Ok<TripDetails>();
        Assert.Equal(new DateOnly(2027, 1, 5), d.Participants.Single().Payments.Single(x => x.Id == rest.Id).PaidOn);

        var msg = await c.PostAsJsonAsync($"/api/trips/{t.Id}/participants/{id}/payments/rest", new PayRestInput(null)).Invalid("paidOn");
        Assert.Contains("już wszystko opłacone", msg);
    }

    [Fact]
    public async Task Cost_paid_in_full_from_list_gets_today_and_date_can_be_changed()
    {
        var t = await c.CreateTrip(organized: false, payers: 2, organizers: 0);
        var cost = (await c.AddCost(t.Id, 300, ApiClient.Lodging, "Hotel")).Costs.Single();
        var d = await c.PostAsJsonAsync($"/api/trips/{t.Id}/costs/{cost.Id}/payments/rest", new PayRestInput(null)).Ok<TripDetails>();
        var pay = d.Costs.Single().Payments.Single();
        Assert.Equal((300m, ApiFactory.Today), (pay.Amount, pay.PaidOn));

        d = await c.PutAsJsonAsync($"/api/trips/{t.Id}/costs/{cost.Id}/payments/{pay.Id}", new PaymentDateInput(new DateOnly(2026, 12, 1))).Ok<TripDetails>();
        Assert.Equal(new DateOnly(2026, 12, 1), d.Costs.Single().Payments.Single().PaidOn);

        await c.PutAsJsonAsync($"/api/trips/{t.Id}/costs/{cost.Id}/payments/{pay.Id}", new PaymentDateInput(null)).Invalid("paidOn");
        await c.PutAsJsonAsync($"/api/trips/{t.Id}/costs/{cost.Id}/payments/{Guid.NewGuid()}", new PaymentDateInput(ApiFactory.Today))
            .Fails(HttpStatusCode.NotFound);
    }
}
