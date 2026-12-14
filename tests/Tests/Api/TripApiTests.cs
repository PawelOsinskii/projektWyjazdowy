using System.Net;
using System.Net.Http.Json;
using Api.Endpoints;
using Domain;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Tests.Api;

[Collection("api")]
public class TripApiTests(ApiFactory api)
{
    readonly HttpClient c = api.CreateClient();

    [Fact]
    public async Task Create_returns_details_with_summary()
    {
        var t = await c.CreateTrip(payers: 8, organizers: 2, price: 700, name: "  Narty Austria  ");
        Assert.Equal("Narty Austria", t.Name);
        Assert.True(t.Organized);
        Assert.Empty(t.Rates);
        Assert.Equal(10, t.Summary.People);
        Assert.Equal(5600, t.Summary.ProfitAtFullPayment);
    }

    [Fact]
    public async Task Family_trip_ignores_organizers()
    {
        var t = await c.CreateTrip(organized: false, payers: 4, organizers: 2);
        Assert.Equal(0, t.Organizers);
        Assert.Equal(4, t.Summary.People);
    }

    [Theory]
    [InlineData("", 8, 0, "name")]
    [InlineData("Wyjazd", 0, 0, "plannedPayers")]
    [InlineData("Wyjazd", 8, -1, "organizers")]
    public async Task Create_validates_input(string name, int payers, int organizers, string field)
    {
        var message = await c.PostAsJsonAsync("/api/trips", new TripInput(name, true, payers, organizers)).Invalid(field);
        Assert.NotEmpty(message);
    }

    [Fact]
    public async Task Validation_messages_are_in_polish()
    {
        var message = await c.PostAsJsonAsync("/api/trips", new TripInput("x", true, 1, 0, PricePerPerson: -5)).Invalid("pricePerPerson");
        Assert.Equal("Cena od osoby nie może być ujemna.", message);
    }

    [Fact]
    public async Task Get_returns_details_and_404_for_unknown()
    {
        var t = await c.CreateTrip();
        Assert.Equal(t.Id, (await c.GetAsync($"/api/trips/{t.Id}").Ok<TripDetails>()).Id);
        Assert.Equal("Nie znaleziono: wyjazd.", await c.GetAsync($"/api/trips/{Guid.NewGuid()}").Fails(HttpStatusCode.NotFound));
    }

    [Fact]
    public async Task Update_changes_price_rate_and_target_profit_but_not_type()
    {
        var t = await c.CreateTrip(payers: 8);
        await c.AddCost(t.Id, 4000);
        var u = await c.PutAsJsonAsync($"/api/trips/{t.Id}",
            new TripInput("Nowa nazwa", Organized: false, 8, 2, EurRate: 4.25m, PricePerPerson: 650, TargetProfit: 800)).Ok<TripDetails>();
        Assert.Equal("Nowa nazwa", u.Name);
        Assert.True(u.Organized);
        Assert.Equal(4.25m, u.Rates.Single(r => r.Code == "EUR").Rate);
        Assert.Equal(650, u.PricePerPerson);
        Assert.Equal(600, u.Summary.SuggestedPrice); // (4000 + 800) / 8
    }

    [Fact]
    public async Task Update_validates_eur_rate()
    {
        var t = await c.CreateTrip();
        await c.PutAsJsonAsync($"/api/trips/{t.Id}", new TripInput("x", true, 8, 2, EurRate: 0)).Invalid("eurRate");
    }

    [Fact]
    public async Task List_contains_created_trip()
    {
        var t = await c.CreateTrip();
        var list = await c.GetAsync("/api/trips").Ok<List<TripListItem>>();
        Assert.Contains(list, x => x.Id == t.Id);
    }

    [Fact]
    public async Task Delete_removes_trip_with_costs_participants_and_payments()
    {
        var t = await c.CreateTrip();
        await c.AddCost(t.Id, 100);
        var p = (await c.AddParticipant(t.Id, "Jan Kowalski")).Participants.Single();
        await c.AddPayment(t.Id, p.Id, 100);

        Assert.Equal(HttpStatusCode.NoContent, (await c.DeleteAsync($"/api/trips/{t.Id}")).StatusCode);

        await using var db = api.CreateDb();
        Assert.False(await db.Trips.AnyAsync(x => x.Id == t.Id));
        Assert.False(await db.Set<Cost>().AnyAsync(x => EF.Property<Guid>(x, "TripId") == t.Id));
        Assert.False(await db.Set<Participant>().AnyAsync(x => x.Id == p.Id));
        Assert.False(await db.Set<Payment>().AnyAsync(x => EF.Property<Guid>(x, "ParticipantId") == p.Id));
        Assert.Equal(HttpStatusCode.NotFound, (await c.DeleteAsync($"/api/trips/{t.Id}")).StatusCode);
    }

    [Fact]
    public async Task Price_preview_changes_nothing_and_set_price_for_all_applies_it()
    {
        var t = await c.CreateTrip(payers: 2, organizers: 0, price: 700);
        await c.AddCost(t.Id, 1000);
        await c.AddParticipant(t.Id, "Jan Kowalski");
        t = await c.AddParticipant(t.Id, "Anna Nowak", amountDue: 500);

        var preview = await c.PostAsJsonAsync($"/api/trips/{t.Id}/price/preview", new PriceInput(800)).Ok<PricePreviewDto>();
        Assert.Equal(800 + 500, preview.Summary.ExpectedIncome);
        Assert.Equal(1, preview.IndividualCount);
        var all = await c.PostAsJsonAsync($"/api/trips/{t.Id}/price/preview", new PriceInput(800, true)).Ok<PricePreviewDto>();
        Assert.Equal(1600 - 1000, all.Summary.ProfitAtFullPayment);
        Assert.Equal(700, (await c.GetFromJsonAsync<TripDetails>($"/api/trips/{t.Id}"))!.PricePerPerson);

        var keep = await c.PostAsJsonAsync($"/api/trips/{t.Id}/price", new PriceInput(800)).Ok<TripDetails>();
        Assert.Equal(800, keep.PricePerPerson);
        Assert.Equal(500, keep.Participants.Single(p => p.FullName == "Anna Nowak").AmountDue);

        var d = await c.PostAsJsonAsync($"/api/trips/{t.Id}/price", new PriceInput(900, true)).Ok<TripDetails>();
        Assert.All(d.Participants, p => { Assert.Null(p.AmountDue); Assert.Equal(900, p.Due); });

        await c.PostAsJsonAsync($"/api/trips/{t.Id}/price", new PriceInput(-1)).Invalid("price");
        var family = await c.CreateTrip(organized: false);
        await c.PostAsJsonAsync($"/api/trips/{family.Id}/price/preview", new PriceInput(100)).Invalid("price");
    }

    [Fact]
    public async Task Theme_is_detected_and_can_be_chosen()
    {
        var t = await c.PostAsJsonAsync("/api/trips", new TripInput("Narty – Alpy", false, 2, 0)).Ok<TripDetails>(System.Net.HttpStatusCode.Created);
        Assert.Equal(new ThemeDto("mountains", null), t.Theme);
        t = await c.PutAsJsonAsync($"/api/trips/{t.Id}/theme", new ThemeInput("beach")).Ok<TripDetails>();
        Assert.Equal(new ThemeDto("beach", "beach"), t.Theme);
        var list = await c.GetFromJsonAsync<List<TripListItem>>("/api/trips");
        Assert.Equal("beach", list!.Single(x => x.Id == t.Id).Theme);
        t = await c.PutAsJsonAsync($"/api/trips/{t.Id}/theme", new ThemeInput(null)).Ok<TripDetails>();
        Assert.Equal(new ThemeDto("mountains", null), t.Theme);
        await c.PutAsJsonAsync($"/api/trips/{t.Id}/theme", new ThemeInput("kosmos")).Invalid("theme");
    }
}
