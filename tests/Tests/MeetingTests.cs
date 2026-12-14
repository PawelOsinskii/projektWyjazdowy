using Domain;
using Xunit;

public class MeetingTests
{
    [Fact]
    public void Meeting_text_and_link()
    {
        var t = new Trip { Name = "Belgrad" };
        Assert.Null(Meetings.Text(t));
        Assert.Null(Meetings.MapsLink(t));
        t.MeetingPlace = "Lotnisko Chopina, Terminal A"; t.MeetingDate = new(2027, 6, 16); t.MeetingTime = new(12, 30);
        Assert.Equal("śr. 16.06, 12:30 · Lotnisko Chopina, Terminal A", Meetings.Text(t));
        Assert.EndsWith("Lotnisko%20Chopina%2C%20Terminal%20A", Meetings.MapsLink(t));
        t.MeetingPlace = ""; t.MeetingDate = null;
        Assert.Equal("12:30", Meetings.Text(t));
    }

    [Fact]
    public void Announcements_newest_first_and_whatsapp_text()
    {
        var old = new Announcement { Text = "Stare", CreatedAt = new(2027, 6, 1, 10, 0, 0, TimeSpan.Zero) };
        var fresh = new Announcement { Text = " Kolacja o 20:00 ", CreatedAt = new(2027, 6, 2, 10, 0, 0, TimeSpan.Zero) };
        var t = new Trip { Name = "Belgrad", Announcements = [old, fresh] };
        Assert.Equal([fresh, old], Meetings.Sorted(t));
        Assert.Equal("📢 *Belgrad*\nKolacja o 20:00", Meetings.WhatsApp(t, fresh));
    }
}
