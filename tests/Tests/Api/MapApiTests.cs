using System.Net;
using System.Net.Http.Json;
using Api.Endpoints;
using Xunit;

namespace Tests.Api;

[Collection("api")]
public class MapApiTests(ApiFactory api)
{
    readonly HttpClient c = api.CreateClient();

    [Fact]
    public async Task Tile_is_proxied_and_cached_for_a_week()
    {
        var r = await c.GetAsync("/api/tiles/12/2204/1435.png");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal("image/png", r.Content.Headers.ContentType!.MediaType);
        Assert.Equal(TimeSpan.FromDays(7), r.Headers.CacheControl!.MaxAge);
        Assert.Equal(FakeMapTiles.Png, await r.Content.ReadAsByteArrayAsync());
    }

    [Theory]
    [InlineData("/api/tiles/20/0/0.png")]
    [InlineData("/api/tiles/2/4/0.png")]
    [InlineData("/api/tiles/2/0/4.png")]
    public async Task Invalid_tile_gives_400(string url) => await c.GetAsync(url).Fails(HttpStatusCode.BadRequest);

    [Fact]
    public async Task Service_error_gives_502() => await c.GetAsync("/api/tiles/19/0/0.png").Fails(HttpStatusCode.BadGateway);

    [Fact]
    public async Task Trip_details_have_day_routes()
    {
        var t = await c.CreateTrip(organized: false, payers: 2, organizers: 0);
        var day = new DateOnly(2027, 2, 2);
        await c.PostAsJsonAsync($"/api/trips/{t.Id}/hotels",
            new HotelInput("Hotel", "", "Werona", day.AddDays(-1), day.AddDays(2), 45.43, 10.99, null)).Ok<TripDetails>();
        var d = await c.PostAsJsonAsync($"/api/trips/{t.Id}/plan", new PlanItemInput(day, null, "Arena", null, "sightseeing",
            null, "Arena di Verona", null, 45.439021, 10.9949316, null)).Ok<TripDetails>();
        var route = Assert.Single(d.DayRoutes);
        Assert.Equal((day, 3, 0), (route.Date, route.Stops, route.Skipped));
        Assert.StartsWith("https://www.google.com/maps/dir/?api=1&origin=45.43%2C10.99&destination=45.43%2C10.99&waypoints=45.439021", route.Link);
    }
}
