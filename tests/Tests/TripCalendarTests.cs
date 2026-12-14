using Domain;
using Xunit;

public class TripCalendarTests
{
    static readonly DateTime Now = new(2026, 12, 14, 10, 0, 0, DateTimeKind.Utc);

    static (Trip Trip, Participant Me, Participant Other) Sample()
    {
        var there = new Flight { Number = "LO573", FromCode = "WAW", FromCity = "Warszawa", ToCode = "BEG", ToCity = "Belgrad",
            DepartureDate = new(2027, 6, 16), DepartureTime = new(14, 55), ArrivalTime = new(16, 35) };
        var faroe = new Flight { Number = "RC451", FromCode = "CPH", FromCity = "Kopenhaga", ToCode = "FAE", ToCity = "Vágar",
            DepartureDate = new(2027, 6, 17), DepartureTime = new(10, 0), ArrivalTime = new(11, 0) };
        var me = new Participant { FullName = "Mariusz Zieliński", AmountDue = 1300, Flights = [there] };
        var other = new Participant { FullName = "Krzysztof Lewandowski", AmountDue = 1300, Flights = [there, faroe] };
        var t = new Trip
        {
            Name = "Belgrad U21", Organized = true, Flights = [there, faroe], Participants = [me, other],
            Hotels = [new() { Name = "Nobel Gallery", City = "Belgrad", CheckIn = new(2027, 6, 16), CheckOut = new(2027, 6, 20) }],
            PlanItems = [new() { Title = "Mecz Polska – Serbia", Date = new(2027, 6, 16), Time = new(21, 0), DurationMinutes = 120 },
                         new() { Title = "Pomysł bez godziny", Date = new(2027, 6, 17) }],
            Costs = [new() { Name = "Hotel", Amount = 3909.16m, Currency = "EUR", DueDate = new(2027, 5, 1), AutoPay = true }],
            Rates = [new() { Code = "EUR", Rate = 4.30m }],
            Bookings = [new() { Code = "XAXR6E", Participants = [me] }, new() { Code = "SECRET1", Participants = [other] }],
        };
        return (t, me, other);
    }

    [Fact]
    public void Flight_times_are_converted_from_airport_zone_to_utc()
    {
        var ics = TripCalendar.Ics("x", TripCalendar.ForOrganizer(Sample().Trip, new(2026, 12, 14)), Now);
        Assert.Contains("DTSTART:20270616T125500Z", ics);                 // 14:55 w Warszawie (CEST) = 12:55 UTC
        Assert.Contains("DTEND:20270616T143500Z", ics);                   // 16:35 w Belgradzie (CEST)
        Assert.Contains("DTSTART:20270617T080000Z", ics);                 // 10:00 w Kopenhadze
        Assert.Contains("DTEND:20270617T100000Z", ics);                   // 11:00 na Wyspach Owczych (WEST, UTC+1)
        Assert.Contains("DTSTART:20270616T190000Z", ics);                 // mecz 21:00 w strefie wyjazdu (Belgrad)
        Assert.DoesNotContain("Pomysł bez godziny", ics);
        Assert.Contains("DTSTART;VALUE=DATE:20270616", ics);              // hotel całodniowo
        Assert.Contains("DTEND;VALUE=DATE:20270621", ics);
        Assert.Contains("TRIGGER:-PT180M", ics);
    }

    [Fact]
    public void Organizer_sees_payment_deadlines_participant_never_sees_amounts()
    {
        var (t, me, _) = Sample();
        var org = TripCalendar.Ics("x", TripCalendar.ForOrganizer(t, new(2026, 12, 14)), Now);
        var unfolded = org.Replace("\r\n ", "");
        Assert.Contains("Karta pobierze: Hotel – 3", unfolded);
        Assert.Contains(@"909\,16 EUR", unfolded);

        var panel = ParticipantPanel.Trips(new Person { Id = Guid.NewGuid() }, [], new(2026, 12, 14));   // pusta lista – sprawdzenie API
        Assert.Empty(panel);
        me.PersonId = Guid.NewGuid();
        var mine = ParticipantPanel.Trips(new Person { Id = me.PersonId.Value }, [t], new(2026, 12, 14), Now).Single();
        var ics = TripCalendar.Ics("x", TripCalendar.ForParticipant(mine), Now).Replace("\r\n ", "");
        Assert.Contains("LO573", ics);
        Assert.DoesNotContain("RC451", ics);       // nie jego lot
        Assert.Contains("XAXR6E", ics);
        Assert.DoesNotContain("SECRET1", ics);     // cudza rezerwacja
        Assert.DoesNotContain("3909", ics);
        Assert.DoesNotContain("1300", ics);
        Assert.DoesNotContain("Karta pobierze", ics);
        Assert.Contains("Odprawa online otwarta: LO573", ics);
    }

    [Fact]
    public void Lines_are_folded_and_escaped()
    {
        var e = new CalendarEvent("u@x", new string('ż', 60) + "; a, b", "linia 1\nlinia 2", "", new(2027, 1, 1, 10, 0, 0), new(2027, 1, 1, 11, 0, 0));
        var ics = TripCalendar.Ics("Kalendarz", [e], Now);
        Assert.All(ics.Split("\r\n"), l => Assert.True(System.Text.Encoding.UTF8.GetByteCount(l) <= 75));
        Assert.Contains(@"\; a\, b", ics.Replace("\r\n ", ""));
        Assert.Contains(@"linia 1\nlinia 2", ics);
        Assert.Contains("DTSTART:20270101T100000\r\n", ics);    // bez strefy – godzina „pływająca”
        Assert.StartsWith("BEGIN:VCALENDAR\r\n", ics);
    }

    [Fact]
    public void Unknown_airport_has_no_zone()
    {
        Assert.Null(AirportZones.Of("XYZ"));
        Assert.Equal("Atlantic/Faroe", AirportZones.Of("fae"));
    }

    [Fact]
    public void Check_in_from_other_time_zone_is_counted_in_polish_time()
    {
        // Wylot z Wysp Owczych 12:00 czasu lokalnego (UTC+1 latem) = 13:00 w Polsce; Atlantic Airways – 36 h przed.
        var f = new Flight { Number = "RC 451", FromCode = "FAE", DepartureDate = new(2027, 6, 20), DepartureTime = new(12, 0) };
        Assert.Equal(new DateTime(2027, 6, 20, 13, 0, 0), ParticipantPanel.Departure(f));
        Assert.Equal(new DateTime(2027, 6, 19, 1, 0, 0), CheckIns.OpensAt(f));
        var unknown = new Flight { Number = "XX 1", FromCode = "ZZZ", DepartureDate = new(2027, 6, 20), DepartureTime = new(12, 0) };
        Assert.Equal(new DateTime(2027, 6, 20, 12, 0, 0), ParticipantPanel.Departure(unknown));
    }
}
