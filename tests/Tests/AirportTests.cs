using Domain;
using Xunit;

public class AirportTests
{
    static Flight F(string from, string to, string date, string dep, string arr, string fromCity = "", string toCity = "", string? arrDate = null) => new()
    {
        Number = $"{from}-{to}", FromCode = from, ToCode = to, FromCity = fromCity, ToCity = toCity,
        DepartureDate = DateOnly.Parse(date), DepartureTime = TimeOnly.Parse(dep), ArrivalTime = TimeOnly.Parse(arr),
        ArrivalDate = arrDate is null ? null : DateOnly.Parse(arrDate),
    };

    [Fact]
    public void Be_at_the_airport_90_minutes_before_departure()
    {
        var f = F("WAW", "OSL", "2027-09-22", "07:55", "09:55");
        var a = Airport.For(f, [f]);
        Assert.Equal((new DateOnly(2027, 9, 22), new TimeOnly(6, 25)), (a.BeAtDate!.Value, a.BeAt!.Value));
        Assert.Equal("Na lotnisku najpóźniej o 06:25", a.Text);
        Assert.False(a.IsConnection);
    }

    [Fact]
    public void Early_flight_moves_to_previous_day()
    {
        var f = F("WMI", "MAD", "2027-02-19", "01:00", "05:00");
        Assert.Equal((new DateOnly(2027, 2, 18), new TimeOnly(23, 30)), (Airport.For(f, [f]).BeAtDate!.Value, Airport.For(f, [f]).BeAt!.Value));
    }

    [Fact]
    public void Connecting_flight_shows_connection_time()
    {
        // Wyspy Owcze: WAW → OSL 07:55–09:55, OSL → FAE 11:15.
        var a = F("WAW", "OSL", "2027-09-22", "07:55", "09:55", toCity: "Oslo");
        var b = F("OSL", "FAE", "2027-09-22", "11:15", "12:05", fromCity: "Oslo");
        var info = Airport.For(b, [a, b]);
        Assert.True(info.IsConnection);
        Assert.Equal("Przesiadka: Oslo, 1 h 20 min", info.Text);
        Assert.False(Airport.For(a, [a, b]).IsConnection);
    }

    [Fact]
    public void Long_stopover_or_other_airport_is_not_a_connection()
    {
        // Powrót: FAE → CPH 08:20–11:25, CPH → WAW 17:45 – przesiadka 6 h 20 min (do 12 h).
        var a = F("FAE", "CPH", "2027-09-25", "08:20", "11:25");
        var b = F("CPH", "WAW", "2027-09-25", "17:45", "19:05", fromCity: "Kopenhaga");
        Assert.Equal("Przesiadka: Kopenhaga, 6 h 20 min", Airport.For(b, [a, b]).Text);

        var next = F("CPH", "WAW", "2027-09-26", "17:45", "19:05");        // następnego dnia – nie przesiadka
        Assert.False(Airport.For(next, [a, next]).IsConnection);
        var other = F("BLL", "WAW", "2027-09-25", "17:45", "19:05");      // inne lotnisko
        Assert.False(Airport.For(other, [a, other]).IsConnection);
    }

    [Fact]
    public void Without_codes_connection_is_matched_by_city_and_without_time_nothing_is_shown()
    {
        var a = F("", "", "2027-09-22", "07:55", "09:55", toCity: "Oslo");
        var b = F("", "", "2027-09-22", "11:15", "12:05", fromCity: "oslo");
        Assert.True(Airport.For(b, [a, b]).IsConnection);
        var noTime = new Flight { Number = "X", DepartureDate = new(2027, 1, 1) };
        Assert.Equal("", Airport.For(noTime, [noTime]).Text);
    }

    [Theory]
    [InlineData(45, "45 min")]
    [InlineData(180, "3 h")]
    [InlineData(80, "1 h 20 min")]
    public void Duration(int minutes, string text) => Assert.Equal(text, Airport.Duration(TimeSpan.FromMinutes(minutes)));
}
