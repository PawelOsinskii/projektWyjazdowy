using Domain;
using Xunit;

public class TripPlanTests
{
    // Przykład: Paweł, Franek i Jarek lecą z Warszawy, Piotr dolatuje do nich z Gdańska.
    static Trip Sample()
    {
        var gdn = new Flight
        {
            Number = "LO 3904", FromCode = "GDN", FromCity = "Gdańsk", ToCode = "WAW", ToCity = "Warszawa",
            DepartureDate = new(2027, 2, 12), DepartureTime = new(6, 10), ArrivalTime = new(7, 5),
        };
        var waw = new Flight
        {
            Number = "LO 351", FromCode = "WAW", FromCity = "Warszawa", ToCode = "SZG", ToCity = "Salzburg",
            DepartureDate = new(2027, 2, 12), DepartureTime = new(9, 40), ArrivalTime = new(11, 25),
        };
        Participant P(string name, decimal? due, params Flight[] flights) =>
            new() { FullName = name, AmountDue = due, Flights = [.. flights], Payments = [new() { Amount = 333.33m }] };
        return new Trip
        {
            Name = "Narty – Austria 2027", Organized = true, PlannedPayers = 5, PricePerPerson = 1500,
            Costs = [new() { Name = "Hotel", Amount = 98765.43m }],
            Flights = [waw, gdn],
            Participants =
            [
                P("Paweł", null, waw), P("Franek", 1234.56m, waw), P("Jarek", null, waw),
                P("Piotr", null, gdn, waw), P("Zosia", null),
            ],
            Hotels =
            [
                new() { Name = "Hotel Alpenhof", Address = "Dorfstraße 1, 5700 Zell am See", City = "Zell am See",
                        CheckIn = new(2027, 2, 12), CheckOut = new(2027, 2, 19) },
            ],
        };
    }

    [Fact]
    public void Flights_are_sorted_by_date_and_time()
    {
        Assert.Equal(["LO 3904", "LO 351"], TripPlan.SortedFlights(Sample()).Select(f => f.Number));
    }

    [Fact]
    public void Message_lists_passengers_under_each_flight()
    {
        var m = TripPlan.Message(Sample());
        Assert.Contains("12.02 (pt) 06:10–07:05 · LO 3904 · Gdańsk (GDN) → Warszawa (WAW)\n   ⏰ Na lotnisku najpóźniej o 04:40\n   Lecą: Piotr", m.ReplaceLineEndings("\n"));
        // Reszta grupy wylatuje z Warszawy, a Piotr (dolot z Gdańska) ma tam przesiadkę.
        Assert.Contains("12.02 (pt) 09:40–11:25 · LO 351 · Warszawa (WAW) → Salzburg (SZG)\n   ⏰ Na lotnisku najpóźniej o 08:10 (Franek, Jarek, Paweł)\n   🔁 Przesiadka: Warszawa, 2 h 35 min (Piotr)\n   Lecą: Franek, Jarek, Paweł, Piotr", m.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void Message_shows_participants_without_flight()
    {
        Assert.Contains("Bez przypisanego lotu: Zosia", TripPlan.Message(Sample()));
    }

    [Fact]
    public void Message_contains_hotel_with_dates_address_and_map_link()
    {
        var m = TripPlan.Message(Sample()).ReplaceLineEndings("\n");
        Assert.Contains("Hotel Alpenhof (12.02–19.02)\nDorfstraße 1, 5700 Zell am See\nhttps://www.google.com/maps/search/?api=1&query=", m);
    }

    [Fact]
    public void Message_contains_price_per_person()
    {
        Assert.Contains("*Cena od osoby:* 1 500 zł", TripPlan.Message(Sample()));
    }

    [Fact]
    public void Message_never_contains_costs_profit_payments_or_individual_amounts()
    {
        var m = TripPlan.Message(Sample());
        foreach (var forbidden in new[] { "98", "765", "333", "1234", "1 234", "Zysk", "zysk", "Koszt", "koszt", "Wpłac", "wpłac" })
            Assert.DoesNotContain(forbidden, m);
    }

    [Fact]
    public void Family_trip_message_has_no_price_and_no_participant_section()
    {
        var t = Sample();
        t.Organized = false;
        t.Participants = [];
        var m = TripPlan.Message(t);
        Assert.DoesNotContain("Cena", m);
        Assert.DoesNotContain("Lecą", m);
        Assert.DoesNotContain("Bez przypisanego", m);
    }

    [Fact]
    public void Overnight_flight_shows_plus_one_day()
    {
        var f = new Flight { DepartureDate = new(2027, 2, 12), DepartureTime = new(23, 30), ArrivalDate = new(2027, 2, 13), ArrivalTime = new(5, 15) };
        Assert.Equal("12.02 (pt) 23:30–05:15 (+1)", TripPlan.FlightTime(f));
    }

    [Fact]
    public void Flight_link_uses_number_without_spaces()
    {
        Assert.Equal("https://www.flightradar24.com/data/flights/lo351", TripPlan.FlightLink(new Flight { Number = "LO 351" }));
    }

    [Fact]
    public void Maps_link_prefers_saved_url()
    {
        Assert.Equal("https://maps.google.com/?cid=123", TripPlan.MapsLink(new Hotel { Name = "X", MapsUrl = "https://maps.google.com/?cid=123" }));
    }

    [Fact]
    public void Maps_link_searches_by_name_and_address()
    {
        var link = TripPlan.MapsLink(new Hotel { Name = "Hotel Żółw", Address = "ul. Długa 5", City = "Gdańsk" });
        Assert.Equal("https://www.google.com/maps/search/?api=1&query=Hotel%20%C5%BB%C3%B3%C5%82w%2C%20ul.%20D%C5%82uga%205%2C%20Gda%C5%84sk", link);
    }

    [Fact]
    public void Maps_link_uses_coordinates_for_exact_pin()
    {
        var link = TripPlan.MapsLink(new Hotel { Name = "Alpenhof", Latitude = 47.3239512, Longitude = 12.7962501 });
        Assert.Equal("https://www.google.com/maps/search/?api=1&query=47.323951%2C12.79625", link);
    }

    [Fact]
    public void Pasted_maps_link_wins_over_coordinates()
    {
        var link = TripPlan.MapsLink(new Hotel { Latitude = 1, Longitude = 2, MapsUrl = "https://maps.app.goo.gl/x" });
        Assert.Equal("https://maps.app.goo.gl/x", link);
    }

    [Fact]
    public void Maps_link_does_not_repeat_city_already_in_address()
    {
        var link = TripPlan.MapsLink(new Hotel { Name = "Alpenhof", Address = "Dorfstraße 1, 5700 Zell am See", City = "Zell am See" });
        Assert.EndsWith("query=Alpenhof%2C%20Dorfstra%C3%9Fe%201%2C%205700%20Zell%20am%20See", link);
    }

    [Theory]
    [InlineData("Dorfstraße 1, 5700 Zell am See", "Zell am See", "Dorfstraße 1, 5700 Zell am See")]
    [InlineData("ul. Długa 5", "Gdańsk", "ul. Długa 5, Gdańsk")]
    [InlineData("", "Gdańsk", "Gdańsk")]
    public void Full_address_does_not_repeat_city(string address, string city, string expected) =>
        Assert.Equal(expected, TripPlan.FullAddress(new Hotel { Address = address, City = city }));

    [Fact]
    public void Hotels_without_dates_go_last()
    {
        var t = new Trip { Hotels = [new() { Name = "B" }, new() { Name = "A", CheckIn = new(2027, 2, 15) }, new() { Name = "C", CheckIn = new(2027, 2, 12) }] };
        Assert.Equal(["C", "A", "B"], TripPlan.SortedHotels(t).Select(h => h.Name));
    }
}
