using System.Net;
using System.Net.Http.Json;
using Api.External;
using Api.Endpoints;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Tests.Api;

[Collection("api")]
public class NearbyApiTests(ApiFactory api)
{
    readonly HttpClient c = api.CreateClient();
    const double Lat = 45.439021, Lon = 10.9949316;

    async Task<TripDetails> TripWithHotel()
    {
        var t = await c.CreateTrip(organized: false, payers: 2, organizers: 0);
        return await c.PostAsJsonAsync($"/api/trips/{t.Id}/hotels",
            new HotelInput("Hotel Verona", "Corso Porta Nuova 1", "Werona", new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 4), Lat, Lon, null))
            .Ok<TripDetails>();
    }

    [Fact]
    public async Task Setup_lists_hotel_first_and_all_kinds()
    {
        var t = await TripWithHotel();
        var s = await c.GetFromJsonAsync<NearbySetupDto>($"/api/trips/{t.Id}/nearby?day=2027-02-02");
        Assert.Equal("Hotel Verona", s!.Origins.First().Label);
        Assert.Equal(12, s.Kinds.Count());
        Assert.Contains(s.Kinds, k => k.Key == "stadiums" && k.Label == "Stadiony");
        Assert.Equal([1, 5, 15, 50], s.RadiusesKm);
    }

    [Fact]
    public async Task Search_returns_sorted_results_marks_plan_and_uses_cache()
    {
        var t = await TripWithHotel();
        await c.PostAsJsonAsync($"/api/trips/{t.Id}/plan", new PlanItemInput(null, null, "Arena di Verona", null, "sightseeing",
            null, null, null, null, null, null)).Ok<TripDetails>();
        var fake = (FakePlaceSearch)api.Services.GetRequiredService<IPlaceSearch>();
        var before = fake.NearbyCalls;

        // Punkt trochę inny niż poprzednie testy, żeby nie trafić w pamięć podręczną z innego testu.
        var input = new NearbyInput(Lat + 0.0001, Lon, 5, ["sights", "viewpoints", "stadiums"]);
        var r = await c.PostAsJsonAsync($"/api/trips/{t.Id}/nearby", input).Ok<NearbyResultDto[]>();
        Assert.Equal(["Arena di Verona", "Castel San Pietro", "Stadio Marcantonio Bentegodi"], r.Select(x => x.Name));
        var arena = r[0];
        Assert.True(arena.InPlan);
        Assert.Equal(("sights", "sightseeing", "10 m", "https://www.arena.it"), (arena.Kind, arena.PlanKind, arena.DistanceText, arena.Website));
        Assert.Equal(("stadiums", "Stadiony", "activity"), (r[2].Kind, r[2].KindLabel, r[2].PlanKind));
        Assert.False(r[1].InPlan);

        // Opisy z Wikipedii: Arena – polski opis i artykuł z Wikidanych; stadion – tylko artykuł z OpenStreetMap; zamek – nic.
        Assert.Equal(("amfiteatr rzymski w Weronie", "pl", "Arena w Weronie"), (arena.Description!, arena.WikiLang!, arena.WikiTitle!));
        Assert.Equal((null, "it", "Stadio Marcantonio Bentegodi"), (r[2].Description, r[2].WikiLang!, r[2].WikiTitle!));
        Assert.Null(r[1].WikiTitle);

        // Jedno zapytanie na rodzaj; powtórka bierze wyniki z pamięci.
        Assert.Equal(before + 3, fake.NearbyCalls);
        await c.PostAsJsonAsync($"/api/trips/{t.Id}/nearby", input).Ok<NearbyResultDto[]>();
        Assert.Equal(before + 3, fake.NearbyCalls);

        // Tylko stadiony – z odpowiedzi usługi zostaje stadion (też z pamięci).
        var only = await c.PostAsJsonAsync($"/api/trips/{t.Id}/nearby", input with { Kinds = ["stadiums"] }).Ok<NearbyResultDto[]>();
        Assert.Equal(["Stadio Marcantonio Bentegodi"], only.Select(x => x.Name));
        Assert.Equal(before + 3, fake.NearbyCalls);
    }

    [Fact]
    public async Task Validation_and_service_errors()
    {
        var t = await TripWithHotel();
        var url = $"/api/trips/{t.Id}/nearby";
        await c.PostAsJsonAsync(url, new NearbyInput(null, Lon, 5, ["sights"])).Invalid("latitude");
        await c.PostAsJsonAsync(url, new NearbyInput(Lat, Lon, 7, ["sights"])).Invalid("radiusKm");
        await c.PostAsJsonAsync(url, new NearbyInput(Lat, Lon, 5, [])).Invalid("kinds");
        await c.PostAsJsonAsync(url, new NearbyInput(Lat, Lon, 5, ["kasyna"])).Invalid("kinds");
        var e = await c.PostAsJsonAsync(url, new NearbyInput(-89, Lon, 5, ["sights"])).Fails(HttpStatusCode.BadGateway);
        Assert.Contains("limit", e);
        await c.GetAsync($"/api/trips/{Guid.NewGuid()}/nearby").Fails(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Wiki_summary_returns_extract_or_404()
    {
        var s = await c.GetFromJsonAsync<WikiSummaryDto>("/api/wiki/summary?lang=pl&title=Arena%20w%20Weronie");
        Assert.Equal(("Rzymski amfiteatr z I wieku.", "https://pl.wikipedia.org/wiki/Arena_w_Weronie"), (s!.Extract, s.Url));
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/api/wiki/summary?lang=pl&title=Nic")).StatusCode);
        await c.GetAsync("/api/wiki/summary?lang=&title=x").Invalid("title");
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.CreateAnonymousClient().GetAsync("/api/wiki/summary?lang=pl&title=x")).StatusCode);
    }
}
