using Domain;
using Xunit;

public class DayRouteTests
{
    static readonly DateOnly D1 = new(2027, 1, 30), D2 = new(2027, 1, 31);

    static Trip Trip()
    {
        var t = new Trip();
        t.Hotels.AddRange([
            new Hotel { Name = "Lasserhof", City = "Salzburg", CheckIn = new(2027, 1, 29), CheckOut = D1, Latitude = 47.809115, Longitude = 13.045625 },
            new Hotel { Name = "Bonapace", Address = "Via Monte Spinale 18", City = "Madonna di Campiglio", CheckIn = D1, CheckOut = new(2027, 2, 6),
                Latitude = 46.225522, Longitude = 10.826698 },
        ]);
        t.PlanItems.AddRange([
            new PlanItem { Title = "Bolzano", Date = D1, Order = 1, Latitude = 46.498478, Longitude = 11.35474 },
            new PlanItem { Title = "Przejazd", Date = D1, Order = 0 },                                            // bez miejsca – pomijany
            new PlanItem { Title = "Zameldowanie", Date = D1, Order = 2, Latitude = 46.225522, Longitude = 10.826698 },  // = hotel
            new PlanItem { Title = "Lekcja", Date = D2, Order = 0, PlaceName = "Funivia Grostè", Address = "Madonna di Campiglio" },
        ]);
        return t;
    }

    [Fact]
    public void Travel_day_goes_from_last_nights_hotel_through_stops_to_next_hotel()
    {
        var r = DayRoute.For(Trip(), D1);
        Assert.Equal(["Lasserhof", "Bolzano", "Zameldowanie"], r.Stops.Select(s => s.Label));
        Assert.Equal("https://www.google.com/maps/dir/?api=1&origin=47.809115%2C13.045625&destination=46.225522%2C10.826698" +
                     "&waypoints=46.498478%2C11.35474&travelmode=driving", r.Link);
        Assert.Equal(0, r.Skipped);
    }

    [Fact]
    public void Stop_without_pin_uses_name_and_address_and_round_trip_returns_to_hotel()
    {
        var r = DayRoute.For(Trip(), D2);
        Assert.Equal(["Bonapace", "Lekcja", "Bonapace"], r.Stops.Select(s => s.Label));
        Assert.Contains("&waypoints=Funivia%20Grost%C3%A8%2C%20Madonna%20di%20Campiglio&", r.Link);
    }

    [Fact]
    public void Day_without_places_has_no_route()
    {
        var t = Trip();
        Assert.Null(DayRoute.For(t, new DateOnly(2027, 2, 2)).Link);       // tylko hotel
        Assert.Null(DayRoute.For(new Trip(), D1).Link);
    }

    [Fact]
    public void Without_hotel_maps_start_from_current_location()
    {
        var t = new Trip();
        t.PlanItems.AddRange([
            new PlanItem { Title = "A", Date = D1, Order = 0, Latitude = 1, Longitude = 2 },
            new PlanItem { Title = "B", Date = D1, Order = 1, Latitude = 3, Longitude = 4 },
        ]);
        Assert.Equal("https://www.google.com/maps/dir/?api=1&destination=3%2C4&waypoints=1%2C2&travelmode=driving", DayRoute.For(t, D1).Link);
    }

    [Fact]
    public void More_than_nine_waypoints_are_cut_and_counted()
    {
        var t = new Trip();
        for (var n = 0; n < 12; n++) t.PlanItems.Add(new PlanItem { Title = $"P{n}", Date = D1, Order = n, Latitude = n, Longitude = n });
        var r = DayRoute.For(t, D1);
        Assert.Equal(2, r.Skipped);  // 12 punktów: cel + 11 pośrednich, z czego 9 w linku
        Assert.Equal(9, r.Link!.Split("waypoints=")[1].Split('&')[0].Split("%7C").Length);
    }
}
