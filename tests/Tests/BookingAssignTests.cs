using Domain;
using Xunit;

public class BookingAssignTests
{
    [Fact]
    public void Code_at_participant_joins_or_creates_booking_and_leaves_others()
    {
        var (a, b) = (new Participant { FullName = "A" }, new Participant { FullName = "B" });
        var t = new Trip { Participants = [a, b] };
        Bookings.Assign(t, a, " xnd qfy ");
        var x = Assert.Single(t.Bookings);
        Assert.Equal(("XNDQFY", 0), (x.Code, x.Flights.Count));            // nowa – na wszystkie loty
        Bookings.Assign(t, b, "XNDQFY");
        Assert.Equal([a, b], x.Participants);                               // ten sam numer – wspólna rezerwacja

        Bookings.Assign(t, a, "XNAGMI");
        Assert.Equal(["XNAGMI", "XNDQFY"], Bookings.Sorted(t).Select(r => r.Code));
        Assert.Equal([b], x.Participants);

        Bookings.Assign(t, b, "");                                          // pusty – bez rezerwacji; pusta rezerwacja znika
        Assert.Equal(["XNAGMI"], t.Bookings.Select(r => r.Code));
    }
}
