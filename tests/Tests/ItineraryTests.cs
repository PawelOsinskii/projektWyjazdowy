using Domain;
using Xunit;

public class ItineraryTests
{
    static readonly DateOnly D1 = new(2027, 2, 12), D2 = new(2027, 2, 13), D3 = new(2027, 2, 14);

    static PlanItem Item(string title, DateOnly? date = null, TimeOnly? time = null, int order = 0) =>
        new() { Title = title, Date = date, Time = time, Order = order };

    static string[] Titles(Trip t, DateOnly? date) => Itinerary.ItemsOn(t, date).Select(i => i.Title).ToArray();

    // --- Dni ---

    [Fact]
    public void Days_come_from_trip_dates()
    {
        var t = new Trip { StartDate = D1, EndDate = D3 };
        Assert.Equal([D1, D2, D3], Itinerary.Days(t));
    }

    [Fact]
    public void Without_dates_days_come_from_flights_and_hotels()
    {
        var t = new Trip
        {
            Flights = [new() { DepartureDate = D1 }],
            Hotels = [new() { CheckIn = D1, CheckOut = D3 }],
        };
        Assert.Equal((D1, D3), Itinerary.SuggestedDates(t));
        Assert.Equal([D1, D2, D3], Itinerary.Days(t));
    }

    [Fact]
    public void Items_outside_trip_dates_still_have_their_day()
    {
        var later = new DateOnly(2027, 3, 1);
        var t = new Trip { StartDate = D1, EndDate = D2, PlanItems = [Item("Później", later)] };
        Assert.Equal([D1, D2, later], Itinerary.Days(t));
    }

    [Fact]
    public void No_dates_anywhere_means_no_days()
    {
        Assert.Empty(Itinerary.Days(new Trip { PlanItems = [Item("Pomysł")] }));
    }

    [Fact]
    public void End_before_start_gives_only_item_days()
    {
        Assert.Empty(Itinerary.Days(new Trip { StartDate = D3, EndDate = D1 }));
    }

    // --- Kolejność w dniu ---

    [Fact]
    public void Item_with_time_is_placed_chronologically()
    {
        var t = new Trip { PlanItems = [Item("Śniadanie", D1, new(8, 0), 0), Item("Muzeum", D1, new(11, 0), 1), Item("Kolacja", D1, new(19, 0), 2)] };
        var lunch = Item("Obiad", D1, new(13, 30));
        t.PlanItems.Add(lunch);
        Itinerary.Place(t, lunch);
        Assert.Equal(["Śniadanie", "Muzeum", "Obiad", "Kolacja"], Titles(t, D1));
    }

    [Fact]
    public void Item_without_time_goes_to_the_end_of_the_day()
    {
        var t = new Trip { PlanItems = [Item("A", D1, new(9, 0), 0), Item("B", D1, null, 1)] };
        var c = Item("C", D1);
        t.PlanItems.Add(c);
        Itinerary.Place(t, c);
        Assert.Equal(["A", "B", "C"], Titles(t, D1));
    }

    [Fact]
    public void Untimed_items_keep_their_place_when_a_timed_item_arrives()
    {
        // „Spacer” (bez godziny) ustawiony ręcznie przed „Muzeum 11:00”; nowy punkt 10:00 trafia przed Muzeum.
        var t = new Trip { PlanItems = [Item("Spacer", D1, null, 0), Item("Muzeum", D1, new(11, 0), 1)] };
        var x = Item("Kawa", D1, new(10, 0));
        t.PlanItems.Add(x);
        Itinerary.Place(t, x);
        Assert.Equal(["Spacer", "Kawa", "Muzeum"], Titles(t, D1));
    }

    [Fact]
    public void Moving_to_another_day_renumbers_the_target_day()
    {
        var a = Item("A", D1, null, 0);
        var t = new Trip { PlanItems = [a, Item("B", D1, null, 1), Item("X", D2, null, 0)] };
        a.Date = D2;
        Itinerary.Place(t, a);
        Assert.Equal(["B"], Titles(t, D1));
        Assert.Equal(["X", "A"], Titles(t, D2));
        Assert.Equal([0, 1], Itinerary.ItemsOn(t, D2).Select(i => i.Order));
    }

    [Fact]
    public void Move_up_and_down_within_day()
    {
        var b = Item("B", D1, null, 1);
        var t = new Trip { PlanItems = [Item("A", D1, null, 0), b, Item("C", D1, null, 2), Item("Inny dzień", D2)] };
        Assert.True(Itinerary.Move(t, b, -1));
        Assert.Equal(["B", "A", "C"], Titles(t, D1));
        Assert.False(Itinerary.Move(t, b, -1));
        Assert.True(Itinerary.Move(t, b, +1));
        Assert.True(Itinerary.Move(t, b, +1));
        Assert.Equal(["A", "C", "B"], Titles(t, D1));
        Assert.False(Itinerary.Move(t, b, +1));
    }

    [Fact]
    public void Ideas_without_day_are_a_separate_list()
    {
        var t = new Trip { PlanItems = [Item("Pomysł 1"), Item("Dzień", D1), Item("Pomysł 2", order: 1)] };
        Assert.Equal(["Pomysł 1", "Pomysł 2"], Titles(t, null));
    }

    // --- Linki ---

    [Fact]
    public void Maps_link_for_plan_item()
    {
        Assert.Equal("https://www.google.com/maps/search/?api=1&query=47.5%2C12.25",
            Itinerary.MapsLink(new PlanItem { Latitude = 47.5, Longitude = 12.25 }));
        Assert.Equal("https://www.google.com/maps/search/?api=1&query=Zamek%2C%20Salzburg",
            Itinerary.MapsLink(new PlanItem { PlaceName = "Zamek", Address = "Salzburg" }));
        Assert.Null(Itinerary.MapsLink(new PlanItem { Title = "Odpoczynek" }));
    }
}
