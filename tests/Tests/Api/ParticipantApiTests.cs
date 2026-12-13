using System.Net;
using System.Net.Http.Json;
using Api.Endpoints;
using Xunit;

namespace Tests.Api;

[Collection("api")]
public class ParticipantApiTests(ApiFactory api)
{
    readonly HttpClient c = api.CreateClient();

    [Fact]
    public async Task Participant_without_amount_pays_trip_price()
    {
        var t = await c.CreateTrip(price: 700);
        var p = (await c.AddParticipant(t.Id, " Anna Nowak ")).Participants.Single();
        Assert.Equal("Anna Nowak", p.FullName);
        Assert.Null(p.AmountDue);
        Assert.Equal((700m, 0m, 700m), (p.Due, p.Paid, p.Remaining));
    }

    [Fact]
    public async Task Individual_amount_and_payments()
    {
        var t = await c.CreateTrip(price: 700);
        var id = (await c.AddParticipant(t.Id, "Jan", 600)).Participants.Single().Id;
        await c.AddPayment(t.Id, id, 200, new DateOnly(2026, 11, 1));
        var d = await c.AddPayment(t.Id, id, 150.50m, new DateOnly(2026, 10, 1));
        var p = d.Participants.Single();
        Assert.Equal((600m, 350.50m, 249.50m), (p.Due, p.Paid, p.Remaining));
        Assert.Equal([new DateOnly(2026, 10, 1), new DateOnly(2026, 11, 1)], p.Payments.Select(x => x.PaidOn)); // po dacie
        Assert.Equal(350.50m, d.Summary.Paid);
    }

    [Fact]
    public async Task Payment_date_defaults_to_today()
    {
        var t = await c.CreateTrip();
        var id = (await c.AddParticipant(t.Id, "Jan")).Participants.Single().Id;
        var p = (await c.AddPayment(t.Id, id, 100)).Participants.Single();
        Assert.Equal(DateOnly.FromDateTime(DateTime.Now), p.Payments.Single().PaidOn);
    }

    [Fact]
    public async Task Overpayment_leaves_nothing_to_pay()
    {
        var t = await c.CreateTrip(price: 500);
        var id = (await c.AddParticipant(t.Id, "Jan")).Participants.Single().Id;
        var p = (await c.AddPayment(t.Id, id, 600)).Participants.Single();
        Assert.Equal(0, p.Remaining);
    }

    [Fact]
    public async Task Edit_participant_and_clear_individual_amount()
    {
        var t = await c.CreateTrip(price: 700);
        var id = (await c.AddParticipant(t.Id, "Jan", 500)).Participants.Single().Id;
        var p = (await c.PutAsJsonAsync($"/api/trips/{t.Id}/participants/{id}", new ParticipantInput("Jan Kowalski", null))
            .Ok<TripDetails>()).Participants.Single();
        Assert.Equal(("Jan Kowalski", (decimal?)null, 700m), (p.FullName, p.AmountDue, p.Due));
    }

    [Fact]
    public async Task Delete_payment_and_participant()
    {
        var t = await c.CreateTrip();
        var pid = (await c.AddParticipant(t.Id, "Jan")).Participants.Single().Id;
        var payId = (await c.AddPayment(t.Id, pid, 100)).Participants.Single().Payments.Single().Id;

        var d = await c.DeleteAsync($"/api/trips/{t.Id}/participants/{pid}/payments/{payId}").Ok<TripDetails>();
        Assert.Empty(d.Participants.Single().Payments);

        d = await c.DeleteAsync($"/api/trips/{t.Id}/participants/{pid}").Ok<TripDetails>();
        Assert.Empty(d.Participants);
    }

    [Fact]
    public async Task Listed_participants_above_plan_increase_payers()
    {
        var t = await c.CreateTrip(payers: 1, organizers: 0);
        await c.AddParticipant(t.Id, "A");
        var d = await c.AddParticipant(t.Id, "B");
        Assert.Equal(2, d.Summary.Payers);
    }

    [Fact]
    public async Task Family_trip_has_no_participants()
    {
        var t = await c.CreateTrip(organized: false);
        Assert.Equal("Wyjazd rodzinny nie ma uczestników ani wpłat.",
            await c.PostAsJsonAsync($"/api/trips/{t.Id}/participants", new ParticipantInput("Jan", null)).Fails(HttpStatusCode.BadRequest));
    }

    [Fact]
    public async Task Validation()
    {
        var t = await c.CreateTrip();
        await c.PostAsJsonAsync($"/api/trips/{t.Id}/participants", new ParticipantInput("", null)).Invalid("fullName");
        await c.PostAsJsonAsync($"/api/trips/{t.Id}/participants", new ParticipantInput("Jan", -1)).Invalid("amountDue");
        var id = (await c.AddParticipant(t.Id, "Jan")).Participants.Single().Id;
        Assert.Equal("Kwota wpłaty musi być większa od zera.",
            await c.PostAsJsonAsync($"/api/trips/{t.Id}/participants/{id}/payments", new PaymentInput(0, null)).Invalid("amount"));
        await c.PostAsJsonAsync($"/api/trips/{t.Id}/participants/{Guid.NewGuid()}/payments", new PaymentInput(10, null))
            .Fails(HttpStatusCode.NotFound);
    }
}
