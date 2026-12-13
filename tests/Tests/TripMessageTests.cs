using Domain;
using Xunit;

/// <summary>Wiadomość na WhatsAppa z planem dni (cały wyjazd / jeden dzień / loty i noclegi).</summary>
public class TripMessageTests
{
    static readonly DateOnly Fri = new(2027, 2, 19), Sat = new(2027, 2, 20);

    static Trip Madrid()
    {
        var t = new Trip
        {
            Name = "Madryt", StartDate = Fri, EndDate = Sat,
            Costs = [new() { Name = "Airbnb", Amount = 1244 }],
            Flights = [new() { Number = "FR 1063", FromCode = "WMI", FromCity = "Warszawa", ToCode = "MAD", ToCity = "Madryt",
                DepartureDate = Fri, DepartureTime = new(16, 25), ArrivalTime = new(20, 10) }],
            Hotels = [new() { Name = "Mieszkanie", Address = "Calle de los Estudios 7", City = "Madryt", CheckIn = Fri, CheckOut = Sat,
                Latitude = 40.41179, Longitude = -3.70724 }],
        };
        t.PlanItems.AddRange([
            new PlanItem { Title = "Puerta del Sol", Date = Sat, Order = 0, Time = new(9, 30), Latitude = 40.41686, Longitude = -3.70388 },
            new PlanItem { Title = "Spacer bez godziny", Date = Sat, Order = 1, PlaceName = "La Latina" },
            new PlanItem { Title = "Churros", Date = Fri, Order = 0, Time = new(22, 0) },
            new PlanItem { Title = "Teatro Real", Date = null, Order = 0 },
        ]);
        return t;
    }

    static string Norm(string s) => s.ReplaceLineEndings("\n");

    [Fact]
    public void Whole_trip_has_flights_hotels_days_route_and_ideas()
    {
        var m = Norm(TripPlan.Message(Madrid(), new(MessageScope.All)));
        Assert.Contains("✈️ *Loty*", m);
        Assert.Contains("🏨 *Noclegi*", m);
        Assert.Contains("📅 *Plan dni*\n\n*Dzień 1 · pt 19.02*\n22:00 Churros\n", m);
        Assert.Contains("*Dzień 2 · sb 20.02*\n09:30 Puerta del Sol\n• Spacer bez godziny\n🧭 Trasa: https://www.google.com/maps/dir/", m);
        Assert.Contains("💡 *Do zaplanowania*\n• Teatro Real", m);
        Assert.DoesNotContain("📍", m);
    }

    [Fact]
    public void One_day_has_only_its_flights_and_points()
    {
        var m = Norm(TripPlan.Message(Madrid(), new(MessageScope.Day, Sat)));
        Assert.StartsWith("*Madryt – sb 20.02*\n\n09:30 Puerta del Sol", m);
        Assert.DoesNotContain("Loty", m);
        Assert.DoesNotContain("Noclegi", m);
        Assert.DoesNotContain("Churros", m);
        Assert.DoesNotContain("Teatro", m);

        var fri = Norm(TripPlan.Message(Madrid(), new(MessageScope.Day, Fri)));
        Assert.Contains("FR 1063", fri);
        Assert.Contains("22:00 Churros", fri);
    }

    [Fact]
    public void Map_links_at_each_point_are_optional()
    {
        var m = Norm(TripPlan.Message(Madrid(), new(MessageScope.Day, Sat, MapLinks: true)));
        Assert.Contains("09:30 Puerta del Sol\n   📍 https://www.google.com/maps/search/?api=1&query=40.41686%2C-3.70388\n", m);
        Assert.Contains("• Spacer bez godziny\n   📍 https://www.google.com/maps/search/?api=1&query=La%20Latina\n", m);
    }

    [Fact]
    public void Travel_scope_is_the_old_message_without_days()
    {
        var m = TripPlan.Message(Madrid(), new(MessageScope.Travel));
        Assert.Equal(TripPlan.Message(Madrid()), m);
        Assert.DoesNotContain("Plan dni", m);
        Assert.DoesNotContain("Puerta", m);
    }

    [Fact]
    public void Empty_day_says_so_and_no_costs_ever()
    {
        var t = Madrid();
        Assert.Contains("Brak punktów w planie tego dnia.", TripPlan.Message(t, new(MessageScope.Day, new DateOnly(2027, 2, 25))));
        foreach (var scope in Enum.GetValues<MessageScope>())
            Assert.DoesNotContain("1244", TripPlan.Message(t, new(scope, Sat, true)));
    }
}
