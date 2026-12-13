using System.Net;
using System.Net.Http.Json;
using Api.Endpoints;
using Xunit;

namespace Tests.Api;

/// <summary>Tryb offline: przeglądarka nadaje Id i może wysłać to samo żądanie kilka razy (np. po zerwanym połączeniu).</summary>
[Collection("api")]
public class RetryApiTests(ApiFactory api)
{
    readonly HttpClient c = api.CreateClient();
    static readonly DateOnly Day = new(2027, 2, 12);

    [Fact]
    public async Task Trip_with_client_id_is_created_once()
    {
        var id = Guid.NewGuid();
        var input = new TripInput("Offline " + id, true, 8, 1, Id: id);
        var first = await c.PostAsJsonAsync("/api/trips", input).Ok<TripDetails>(HttpStatusCode.Created);
        var again = await c.PostAsJsonAsync("/api/trips", input).Ok<TripDetails>();
        Assert.Equal(id, first.Id);
        Assert.Equal(id, again.Id);
        Assert.Single(await c.GetAsync("/api/trips").Ok<List<TripListItem>>(), t => t.Id == id);
    }

    [Fact]
    public async Task Cost_retry_does_not_duplicate()
    {
        var t = await c.CreateTrip();
        var input = new CostInput(ApiClient.Other, "Bus", 100, false, false, Guid.NewGuid());
        await c.PostAsJsonAsync($"/api/trips/{t.Id}/costs", input).Ok<TripDetails>();
        var d = await c.PostAsJsonAsync($"/api/trips/{t.Id}/costs", input).Ok<TripDetails>();
        Assert.Equal(input.Id, d.Costs.Single().Id);
        Assert.Equal(100, d.Summary.TotalCost);
    }

    [Fact]
    public async Task Participant_and_payment_retries_do_not_duplicate()
    {
        var t = await c.CreateTrip();
        var p = new ParticipantInput("Jan", null, Id: Guid.NewGuid());
        await c.PostAsJsonAsync($"/api/trips/{t.Id}/participants", p).Ok<TripDetails>();
        await c.PostAsJsonAsync($"/api/trips/{t.Id}/participants", p).Ok<TripDetails>();

        var pay = new PaymentInput(200, Day, Guid.NewGuid());
        var url = $"/api/trips/{t.Id}/participants/{p.Id}/payments";
        await c.PostAsJsonAsync(url, pay).Ok<TripDetails>();
        var d = await c.PostAsJsonAsync(url, pay).Ok<TripDetails>();

        var person = d.Participants.Single();
        Assert.Equal(p.Id, person.Id);
        Assert.Equal(pay.Id, person.Payments.Single().Id);
        Assert.Equal(200, person.Paid);
    }

    [Fact]
    public async Task Flight_and_hotel_retries_do_not_duplicate()
    {
        var t = await c.CreateTrip();
        var f = new FlightInput("LO 351", "LOT", "WAW", "", "SZG", "", Day, null, null, null, Guid.NewGuid());
        var h = new HotelInput("Hotel", "", "", null, null, null, null, null, Guid.NewGuid());
        for (var i = 0; i < 2; i++)
        {
            await c.PostAsJsonAsync($"/api/trips/{t.Id}/flights", f).Ok<TripDetails>();
            await c.PostAsJsonAsync($"/api/trips/{t.Id}/hotels", h).Ok<TripDetails>();
        }
        var d = await c.GetAsync($"/api/trips/{t.Id}").Ok<TripDetails>();
        Assert.Equal(f.Id, d.Flights.Single().Id);
        Assert.Equal(h.Id, d.Hotels.Single().Id);
    }

    [Fact]
    public async Task Category_retry_returns_list_instead_of_duplicate_error()
    {
        var input = new CategoryInput("Offline " + Guid.NewGuid(), Guid.NewGuid());
        await c.PostAsJsonAsync("/api/cost-categories", input).Ok<List<CategoryDto>>(HttpStatusCode.Created);
        var list = await c.PostAsJsonAsync("/api/cost-categories", input).Ok<List<CategoryDto>>();
        Assert.Single(list, x => x.Id == input.Id);
    }

    [Fact]
    public async Task Id_used_in_another_trip_is_rejected()
    {
        var other = await c.CreateTrip();
        var id = Guid.NewGuid();
        await c.PostAsJsonAsync($"/api/trips/{other.Id}/costs", new CostInput(ApiClient.Other, "x", 1, false, false, id)).Ok<TripDetails>();
        var t = await c.CreateTrip();
        await c.PostAsJsonAsync($"/api/trips/{t.Id}/costs", new CostInput(ApiClient.Other, "x", 1, false, false, id))
            .Fails(HttpStatusCode.Conflict);
    }

    [Theory]
    [InlineData("plan")]
    [InlineData("participants")]
    public async Task Unreadable_body_gives_400_not_500(string path)
    {
        var t = await c.CreateTrip();
        var content = new ByteArrayContent([.. "{\"title\":\"Z"u8, 0xe9, .. "\",\"fullName\":1}"u8]);
        content.Headers.ContentType = new("application/json");
        Assert.Equal("Niepoprawne dane w zapytaniu.",
            await c.PostAsync($"/api/trips/{t.Id}/{path}", content).Fails(System.Net.HttpStatusCode.BadRequest));
    }
}
