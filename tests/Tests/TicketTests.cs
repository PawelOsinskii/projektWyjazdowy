using Domain;
using Xunit;

public class TicketTests
{
    [Fact]
    public void Participant_sees_own_and_shared_tickets_until_36h_after_return()
    {
        var me = new Participant { FullName = "Mariusz" };
        var other = new Participant { FullName = "Krzysztof" };
        var mine = new TripTicket { Title = "Bilet: Polska – Serbia", ParticipantId = me.Id };
        var theirs = new TripTicket { Title = "Bilet: Polska – Serbia", ParticipantId = other.Id };
        var shared = new TripTicket { Title = "Voucher transfer", ParticipantId = null };
        var t = new Trip { StartDate = new(2027, 6, 16), EndDate = new(2027, 6, 20), Participants = [me, other], Tickets = [shared, theirs, mine] };

        Assert.Equal([mine, shared], Tickets.For(t, me, new(2027, 6, 10)));
        Assert.Equal(new DateTime(2027, 6, 22, 12, 0, 0), Tickets.ExpireAt(t));
        Assert.Empty(Tickets.For(t, me, new(2027, 6, 22, 12, 0, 0)));
        Assert.Equal("bilet-polska-serbia.pdf", Tickets.FileName(new TripTicket { Title = "Bilet: Polska – Serbia", ContentType = "application/pdf" }));
    }
}
