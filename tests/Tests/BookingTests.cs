using Domain;
using Xunit;

public class BookingTests
{
    static (Trip T, Flight Out, Flight Back, Participant Mariusz, Participant Krzysiek, Participant Mati) Faroe()
    {
        var o = new Flight { Number = "LO 481", DepartureDate = new(2027, 9, 22) };
        var r = new Flight { Number = "RC 450", DepartureDate = new(2027, 9, 25) };
        Participant P(string n) => new() { FullName = n, Flights = [o, r] };
        var (m, k, mt) = (P("Mariusz"), P("Krzysiek"), P("Mati"));
        var t = new Trip { Organized = true, Flights = [o, r], Participants = [m, k, mt] };
        return (t, o, r, m, k, mt);
    }

    [Fact]
    public void Booking_with_several_people_and_one_with_single_person()
    {
        var (t, o, r, m, k, mt) = Faroe();
        var shared = new Booking { Code = "XNDQFY", Participants = [m, k], Flights = [o, r] };
        var single = new Booking { Code = "XNAGMI", Participants = [mt] };           // bez lotów = wszystkie loty
        t.Bookings = [single, shared];
        Assert.Equal(["XNAGMI", "XNDQFY"], Bookings.ForFlight(t, o).Select(b => b.Code));
        Assert.Equal(["XNDQFY"], Bookings.ForParticipant(t, k).Select(b => b.Code));
        Assert.Empty(Bookings.MissingOn(t, o));
    }

    [Fact]
    public void Passengers_without_booking_are_listed_only_when_trip_uses_bookings()
    {
        var (t, o, r, m, k, mt) = Faroe();
        Assert.Empty(Bookings.MissingOn(t, o));
        t.Bookings = [new Booking { Code = "XNDQFY", Participants = [m, k], Flights = [o] }];
        Assert.Equal(["Mati"], Bookings.MissingOn(t, o).Select(p => p.FullName));
        Assert.Equal(["Krzysiek", "Mariusz", "Mati"], Bookings.MissingOn(t, r).Select(p => p.FullName));   // rezerwacja tylko na wylot
    }

    [Theory]
    [InlineData(" xnd qfy ", "XNDQFY")]
    [InlineData(null, "")]
    public void Code_is_normalized(string? input, string expected) => Assert.Equal(expected, Bookings.Normalize(input));
}
