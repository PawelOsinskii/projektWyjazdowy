using Domain;
using Xunit;

public class NearbyTests
{
    // Arena di Verona i Piazza Bra – ok. 110 m; Werona – Madonna di Campiglio ok. 90 km.
    const double ArenaLat = 45.439021, ArenaLon = 10.9949316;

    static NearbyPlace Place(string name, double lat, double lon, params string[] cats) => new(name, "", lat, lon, cats);

    [Fact]
    public void Distance_is_haversine_in_km()
    {
        Assert.Equal(0, Nearby.DistanceKm(ArenaLat, ArenaLon, ArenaLat, ArenaLon), 6);
        // Warszawa (Pałac Kultury) – Kraków (Rynek): ok. 252 km w linii prostej.
        Assert.InRange(Nearby.DistanceKm(52.2318, 21.0060, 50.0617, 19.9373), 250, 255);
    }

    [Theory]
    [InlineData(0.004, "10 m")]
    [InlineData(0.347, "350 m")]
    [InlineData(1.24, "1,2 km")]
    [InlineData(9.96, "10,0 km")]
    [InlineData(23.4, "23 km")]
    public void Distance_text(double km, string expected) => Assert.Equal(expected, Nearby.DistanceText(km));

    [Fact]
    public void Kind_prefers_specific_viewpoint_and_museum_over_general_sights()
    {
        var all = Enum.GetValues<NearbyKind>();
        Assert.Equal(NearbyKind.Viewpoints, Nearby.KindOf(Place("Castel San Pietro", 0, 0, "tourism.attraction", "tourism.attraction.viewpoint"), all));
        Assert.Equal(NearbyKind.Museums, Nearby.KindOf(Place("Museo", 0, 0, "tourism.sights", "entertainment.museum"), all));
        Assert.Equal(NearbyKind.Sights, Nearby.KindOf(Place("Arena", 0, 0, "tourism.sights.archaeological_site"), all));
        Assert.Equal(NearbyKind.Sights, Nearby.KindOf(Place("Duomo", 0, 0, "tourism.sights.place_of_worship.cathedral"), all));
        // Drobne tablice pamięci (Stolpersteine) i rzeźby to nie „zabytki”.
        Assert.Null(Nearby.KindOf(Place("Maria Anna Heiny", 0, 0, "tourism", "tourism.sights", "tourism.sights.memorial"), all));
        Assert.Null(Nearby.KindOf(Place("Rzeźba", 0, 0, "tourism.attraction.artwork.sculpture"), all));
        Assert.Equal(NearbyKind.Ski, Nearby.KindOf(Place("Gondola", 0, 0, "ski.lift.gondola"), all));
        Assert.Null(Nearby.KindOf(Place("Bar", 0, 0, "catering.bar"), all));
        // Szukano tylko zabytków – sam punkt widokowy nie jest zabytkiem.
        Assert.Null(Nearby.KindOf(Place("Castel", 0, 0, "tourism.attraction.viewpoint"), [NearbyKind.Sights]));
    }

    [Theory]
    [InlineData(NearbyKind.Restaurants, PlanItemKind.Food)]
    [InlineData(NearbyKind.Wineries, PlanItemKind.Food)]
    [InlineData(NearbyKind.Museums, PlanItemKind.Sightseeing)]
    [InlineData(NearbyKind.Ski, PlanItemKind.Activity)]
    [InlineData(NearbyKind.Stadiums, PlanItemKind.Activity)]
    [InlineData(NearbyKind.Shopping, PlanItemKind.Other)]
    public void Plan_kind_for_attraction(NearbyKind k, PlanItemKind expected) => Assert.Equal(expected, Nearby.PlanKind(k));

    static Trip MadonnaTrip()
    {
        var t = new Trip();
        t.Hotels.AddRange([
            new Hotel { Name = "Bonapace", CheckIn = new(2027, 1, 30), CheckOut = new(2027, 2, 6), Latitude = 46.2255, Longitude = 10.8267 },
            new Hotel { Name = "Lasserhof", CheckIn = new(2027, 1, 29), CheckOut = new(2027, 1, 30), Latitude = 47.81, Longitude = 13.04 },
            new Hotel { Name = "Bez pinezki", CheckIn = new(2027, 2, 6), CheckOut = new(2027, 2, 7) },
        ]);
        return t;
    }

    [Theory]
    [InlineData("2027-01-29", "Lasserhof")]
    [InlineData("2027-01-30", "Bonapace")]   // wymeldowanie z Lasserhof, nocleg w Bonapace
    [InlineData("2027-02-05", "Bonapace")]
    [InlineData("2027-02-06", "Bonapace")]   // nocleg bez pinezki – hotel, z którego się wyjeżdża
    [InlineData(null, "Lasserhof")]          // bez dnia – pierwszy hotel
    public void Hotel_for_the_day(string? day, string expected) =>
        Assert.Equal(expected, Nearby.HotelOn(MadonnaTrip(), day is null ? null : DateOnly.Parse(day))!.Name);

    [Fact]
    public void Origins_start_with_hotel_for_the_day_then_plan_items_of_that_day()
    {
        var t = MadonnaTrip();
        t.PlanItems.AddRange([
            new PlanItem { Title = "Werona", PlaceName = "Arena di Verona", Date = new(2027, 2, 3), Latitude = ArenaLat, Longitude = ArenaLon },
            new PlanItem { Title = "Trydent", Date = new(2027, 2, 1), Latitude = 46.07, Longitude = 11.12 },
            new PlanItem { Title = "Bez pinezki", Date = new(2027, 2, 3) },
        ]);
        var o = Nearby.Origins(t, new DateOnly(2027, 2, 3));
        Assert.Equal(["Bonapace", "Lasserhof", "Arena di Verona", "Trydent"], o.Select(x => x.Label));
        Assert.Equal(["hotel", "hotel", "plan", "plan"], o.Select(x => x.Source));
    }

    [Fact]
    public void Results_are_filtered_deduplicated_sorted_and_marked_in_plan()
    {
        var t = new Trip();
        t.PlanItems.Add(new PlanItem { Title = "Arena", Latitude = ArenaLat + 0.0002, Longitude = ArenaLon });   // ok. 22 m
        t.PlanItems.Add(new PlanItem { Title = "Hotel", Latitude = 45.4475 + 0.0004, Longitude = 11.0005 });    // ok. 45 m – to nie ten sam punkt
        var found = new[]
        {
            Place("Castel San Pietro", 45.4475, 11.0005, "tourism.attraction.viewpoint"),
            Place("Arena di Verona", ArenaLat, ArenaLon, "tourism.sights.archaeological_site"),
            Place("Arena di Verona", ArenaLat + 0.0001, ArenaLon, "tourism.sights.archaeological_site"),   // duplikat
            Place("", 45.44, 10.99, "tourism.sights.castle"),                                    // bez nazwy
            Place("Daleko", 45.6, 11.3, "tourism.sights.castle"),                                // poza promieniem
            Place("Bar", 45.44, 10.99, "catering.bar"),                                   // nie szukany rodzaj
        };
        var r = Nearby.Results(t, ArenaLat, ArenaLon, 5, [NearbyKind.Sights, NearbyKind.Viewpoints], found);
        Assert.Equal(["Arena di Verona", "Castel San Pietro"], r.Select(x => x.Place.Name));
        Assert.Equal([true, false], r.Select(x => x.InPlan));
        Assert.Equal(NearbyKind.Viewpoints, r[1].Kind);
        Assert.InRange(r[1].DistanceKm, 1.0, 1.2);
    }
}
