using System.Net.Http.Json;
using Api.Endpoints;
using Xunit;

namespace Tests.Api;

[Collection("api")]
public class RoomApiTests(ApiFactory api)
{
    readonly HttpClient c = api.CreateClient();

    static HotelInput Hotel(decimal? price = null, string currency = "PLN", RoomInput[]? rooms = null) =>
        new("Hotel Hafnia", "Áarvegur 4-10", "Tórshavn", new(2027, 9, 22), new(2027, 9, 25), null, null, null,
            Price: price, Currency: currency, Rooms: rooms);

    [Fact]
    public async Task Hotel_price_creates_cost_rooms_sum_and_assignments()
    {
        var t = await c.CreateTrip(price: 4000);
        var d = await c.PostAsJsonAsync($"/api/trips/{t.Id}/participants", new ParticipantInput("Mariusz Testowy", null)).Ok<TripDetails>();
        d = await c.PostAsJsonAsync($"/api/trips/{t.Id}/participants", new ParticipantInput("Paweł Organizator", 999, Organizer: true)).Ok<TripDetails>();
        var mariusz = d.Participants.Single(p => p.FullName == "Mariusz Testowy");
        var paweł = d.Participants.Single(p => p.Organizer);
        Assert.Equal((0m, (decimal?)null), (paweł.Due, paweł.AmountDue));

        // Cena ręczna → koszt „Nocleg” za grupę.
        d = await c.PostAsJsonAsync($"/api/trips/{t.Id}/hotels", Hotel(3000)).Ok<TripDetails>();
        var h = d.Hotels.Single();
        var cost = d.Costs.Single(x => x.HotelId == h.Id);
        Assert.Equal((3000m, "Hotel Hafnia", false, h.CostId), (cost.Amount, cost.Name, cost.PerPerson, (Guid?)cost.Id));

        // Pokoje: cena = suma pokoi (ręczna przestaje obowiązywać); niepełny pokój jest w porządku.
        var rooms = new RoomInput[]
        {
            new(null, "Pokój 1", 3, "łóżko małżeńskie + pojedyncze", 1200, [mariusz.Id]),
            new(null, "Pokój 2", 1, "", 800, [paweł.Id, mariusz.Id]),
        };
        d = await c.PutAsJsonAsync($"/api/trips/{t.Id}/hotels/{h.Id}", Hotel(3000, rooms: rooms)).Ok<TripDetails>();
        h = d.Hotels.Single();
        Assert.Equal((2000m, (decimal?)null), (h.Total!.Value, h.Price));
        Assert.Equal(2000, d.Costs.Single(x => x.HotelId == h.Id).Amount);
        Assert.Equal(["Pokój 1", "Pokój 2"], h.Rooms.Select(r => r.Name));
        Assert.Equal(["Mariusz Testowy"], h.Rooms.First().People);
        Assert.Equal(2, h.RoomIssues.Count());                         // za dużo osób + Mariusz w dwóch pokojach
        Assert.Empty(h.WithoutRoom);

        // Koszt hotelu: kwoty nie zmienisz w Kosztach, usunąć się go nie da.
        var cid = h.CostId!.Value;
        d = await c.PutAsJsonAsync($"/api/trips/{t.Id}/costs/{cid}", new CostInput(Domain.CostCategory.NightsId, "Inna nazwa", 1, false, false, DueDate: new(2027, 9, 1)))
            .Ok<TripDetails>();
        var after = d.Costs.Single(x => x.Id == cid);
        Assert.Equal((2000m, "Hotel Hafnia", (DateOnly?)new(2027, 9, 1)), (after.Amount, after.Name, after.DueDate));
        await c.DeleteAsync($"/api/trips/{t.Id}/costs/{cid}").Invalid("id");

        // Usunięcie uczestnika zdejmuje go z pokoju; bez pokoi i ceny koszt znika.
        d = await c.DeleteAsync($"/api/trips/{t.Id}/participants/{paweł.Id}").Ok<TripDetails>();
        Assert.Equal(["Mariusz Testowy"], d.Hotels.Single().Rooms.Last().People);
        d = await c.PutAsJsonAsync($"/api/trips/{t.Id}/hotels/{h.Id}", Hotel(rooms: [])).Ok<TripDetails>();
        Assert.DoesNotContain(d.Costs, x => x.HotelId == h.Id);
    }

    [Fact]
    public async Task Paid_hotel_cost_protects_price_and_hotel()
    {
        var t = await c.CreateTrip();
        var d = await c.PostAsJsonAsync($"/api/trips/{t.Id}/hotels", Hotel(1500)).Ok<TripDetails>();
        var h = d.Hotels.Single();
        await c.PostAsJsonAsync($"/api/trips/{t.Id}/costs/{h.CostId}/payments", new PaymentInput(500, new(2027, 1, 5))).Ok<TripDetails>();
        await c.PutAsJsonAsync($"/api/trips/{t.Id}/hotels/{h.Id}", Hotel()).Invalid("price");
        await c.DeleteAsync($"/api/trips/{t.Id}/hotels/{h.Id}").Invalid("price");
        d = await c.PutAsJsonAsync($"/api/trips/{t.Id}/hotels/{h.Id}", Hotel(1800)).Ok<TripDetails>();
        Assert.Equal(1300, d.Costs.Single().Remaining);
    }

    [Fact]
    public async Task Validation()
    {
        var t = await c.CreateTrip();
        await c.PostAsJsonAsync($"/api/trips/{t.Id}/hotels", Hotel(-5)).Invalid("price");
        await c.PostAsJsonAsync($"/api/trips/{t.Id}/hotels", Hotel(currency: "XYZ")).Invalid("currency");
        await c.PostAsJsonAsync($"/api/trips/{t.Id}/hotels", Hotel(rooms: [new(null, "", 2, null, null, null)])).Invalid("rooms");
        await c.PostAsJsonAsync($"/api/trips/{t.Id}/hotels", Hotel(rooms: [new(null, "P", 0, null, null, null)])).Invalid("rooms");
        await c.PostAsJsonAsync($"/api/trips/{t.Id}/hotels", Hotel(rooms: [new(null, "P", 2, null, null, [Guid.NewGuid()])])).Invalid("rooms");
    }
}
