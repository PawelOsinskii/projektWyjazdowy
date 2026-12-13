using Domain;
using Xunit;

public class TripPeriodTests
{
    static readonly DateOnly Today = new(2027, 2, 15);

    static Trip T(string name, DateOnly? start = null, DateOnly? end = null) => new() { Name = name, StartDate = start, EndDate = end };

    [Theory]
    [InlineData("2027-02-20", "2027-02-25", TripStatus.Upcoming)]
    [InlineData("2027-02-10", "2027-02-15", TripStatus.Ongoing)]   // dzień powrotu = dziś – jeszcze trwa
    [InlineData("2027-02-15", "2027-02-18", TripStatus.Ongoing)]
    [InlineData("2027-02-01", "2027-02-14", TripStatus.Past)]
    public void Status_depends_on_return_day(string start, string end, TripStatus expected) =>
        Assert.Equal(expected, TripPeriod.Of(T("x", DateOnly.Parse(start), DateOnly.Parse(end)), Today).Status);

    [Fact]
    public void Dates_come_from_flights_when_not_set_and_missing_dates_are_reported()
    {
        var t = T("Madryt");
        t.Flights = [new() { Number = "FR 1", DepartureDate = new(2027, 2, 1) }, new() { Number = "FR 2", DepartureDate = new(2027, 2, 4) }];
        Assert.Equal(new TripPeriod(new(2027, 2, 1), new(2027, 2, 4), TripStatus.Past), TripPeriod.Of(t, Today));
        Assert.Equal(TripStatus.NoDates, TripPeriod.Of(T("Bez dat"), Today).Status);
    }

    [Fact]
    public void Sort_ongoing_upcoming_nearest_first_then_no_dates_then_past_newest_first()
    {
        var trips = new[]
        {
            T("Stary", new(2026, 5, 1), new(2026, 5, 3)),
            T("Daleki", new(2027, 9, 22), new(2027, 9, 25)),
            T("Bez dat"),
            T("Trwa", new(2027, 2, 14), new(2027, 2, 16)),
            T("Świeży", new(2027, 1, 29), new(2027, 2, 7)),
            T("Bliski", new(2027, 2, 19), new(2027, 2, 22)),
        };
        Assert.Equal(["Trwa", "Bliski", "Daleki", "Bez dat", "Świeży", "Stary"],
            TripPeriod.Sort(trips, t => TripPeriod.Of(t, Today), t => t.Name).Select(t => t.Name));
    }
}
