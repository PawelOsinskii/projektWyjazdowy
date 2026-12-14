using Domain;
using Xunit;

public class ParticipantPanelTests
{
    static readonly DateOnly Today = new(2027, 1, 10);
    static readonly Person Mariusz = new() { FirstName = "Mariusz", LastName = "K" };

    static Flight Fl(string n, string from, string to, DateOnly d, string dep, string arr) =>
        new() { Number = n, FromCode = from, ToCode = to, FromCity = from, ToCity = to, DepartureDate = d,
            DepartureTime = TimeOnly.Parse(dep), ArrivalTime = TimeOnly.Parse(arr) };

    static Trip Faroe(out Participant me)
    {
        var day = new DateOnly(2027, 9, 22);
        var (f1, f2, back) = (Fl("LO 481", "WAW", "OSL", day, "07:55", "09:55"), Fl("RC 435", "OSL", "FAE", day, "11:15", "12:05"),
            Fl("XX 1", "FAE", "WAW", day.AddDays(3), "08:00", "12:00"));
        me = new Participant { FullName = "Mariusz K", PersonId = Mariusz.Id, Flights = [f1, f2] };
        var kris = new Participant { FullName = "Krzysztof G", Flights = [f1, f2, back] };
        var ala = new Participant { FullName = "Ala B" };
        var hotel = new Hotel { Name = "Hafnia", CheckIn = day, CheckOut = day.AddDays(3),
            Rooms = [new() { Name = "Pokój 1", Participants = [me, kris] }, new() { Name = "Pokój 2", Participants = [ala] }] };
        var t = new Trip { Name = "Wyspy Owcze", StartDate = day, EndDate = day.AddDays(3), Flights = [f1, f2, back],
            Participants = [me, kris, ala], Hotels = [hotel] };
        t.Bookings = [new() { Code = "XNDQFY", Participants = [me, kris] }, new() { Code = "ONLYKRIS", Participants = [kris] }];
        return t;
    }

    [Fact]
    public void Trip_shows_only_my_flights_my_bookings_room_and_companions()
    {
        var t = Faroe(out var me);
        var p = ParticipantPanel.For(t, me, Today);
        Assert.Equal(["LO 481", "RC 435"], p.Flights.Select(f => f.Flight.Number));
        Assert.Equal("Na lotnisku najpóźniej o 06:25", p.Flights[0].Airport.Text);
        Assert.Equal("Przesiadka: OSL, 1 h 20 min", p.Flights[1].Airport.Text);
        Assert.All(p.Flights, f => Assert.Equal(["XNDQFY"], f.BookingCodes));         // nigdy cudzych numerów
        Assert.Equal(("LOT", "https://www.lot.com/pl/pl/odprawa-online"), (p.Flights[0].AirlineName, p.Flights[0].CheckInUrl));
        var room = Assert.Single(p.Rooms);
        Assert.Equal("Pokój 1", room.Room.Name);
        Assert.Equal(["Krzysztof G"], room.Roommates);
        Assert.Equal(["Ala B", "Krzysztof G"], p.Companions);
    }

    [Fact]
    public void Trips_order_nearest_first_then_history()
    {
        var future = Faroe(out _);
        var past = new Trip { Name = "Narty 2026", StartDate = new(2026, 2, 1), EndDate = new(2026, 2, 8),
            Participants = [new() { FullName = "Mariusz K", PersonId = Mariusz.Id }] };
        var soon = new Trip { Name = "Madryt", StartDate = new(2027, 2, 19), EndDate = new(2027, 2, 23),
            Participants = [new() { FullName = "Mariusz K", PersonId = Mariusz.Id }] };
        var notMine = new Trip { Name = "Inny", StartDate = new(2027, 1, 20), EndDate = new(2027, 1, 22) };
        var list = ParticipantPanel.Trips(Mariusz, [future, past, soon, notMine], Today);
        Assert.Equal(["Madryt", "Wyspy Owcze", "Narty 2026"], list.Select(x => x.Trip.Name));
        Assert.Equal("Madryt", ParticipantPanel.Nearest(list)!.Trip.Name);
        Assert.Null(ParticipantPanel.Nearest([list[2]]));
    }

    [Fact]
    public void Document_warnings_against_nearest_trip()
    {
        var t = Faroe(out var me);
        var nearest = ParticipantPanel.For(t, me, Today);
        var person = new Person
        {
            Documents =
            [
                new() { Kind = DocumentKind.Passport, Number = "SECRET", ExpiresOn = new(2027, 9, 23) },
                new() { Kind = DocumentKind.IdCard, ExpiresOn = new(2026, 12, 1) },
            ],
        };
        var docs = ParticipantPanel.Documents(person, nearest, Today);
        Assert.Equal([DocumentKind.IdCard, DocumentKind.Passport], docs.Select(d => d.Kind));
        Assert.Equal("dokument nieważny", docs[0].Warning);
        Assert.Equal("wygasa przed powrotem z wyjazdu Wyspy Owcze", docs[1].Warning);
    }

    [Theory]
    [InlineData("FR 1063", "", "Ryanair", "https://www.ryanair.com/pl/pl/check-in")]
    [InlineData("w61234", "", "Wizz Air", "https://wizzair.com/pl-pl#/check-in")]
    [InlineData("ZZ 9", "Air Zet", "Air Zet", "https://www.google.com/search?q=odprawa%20online%20Air%20Zet")]
    public void Airline_check_in_pages(string number, string airline, string name, string url)
    {
        var f = new Flight { Number = number, Airline = airline };
        Assert.Equal((name, url), (Airlines.Name(f), Airlines.CheckInUrl(f)));
    }

    [Theory]
    [InlineData("+48 600 100 200", "48600100200")]
    [InlineData("600100200", "48600100200")]
    [InlineData("0048 600 100 200", "48600100200")]
    [InlineData("+298 123456", "298123456")]
    public void WhatsApp_number(string phone, string digits) => Assert.Equal(digits, OrganizerProfile.WhatsAppNumber(phone));

    [Fact]
    public void Check_in_opens_by_airline_rule_and_closes_at_departure()
    {
        var f = Fl("LO 481", "WAW", "OSL", new DateOnly(2027, 9, 22), "07:55", "09:55");   // LOT: 36 h
        Assert.Equal(new DateTime(2027, 9, 20, 19, 55, 0), ParticipantPanel.CheckInOpensAt(f));
        Assert.False(ParticipantPanel.CheckInOpen(f, new DateTime(2027, 9, 20, 19, 54, 0)));
        Assert.True(ParticipantPanel.CheckInOpen(f, new DateTime(2027, 9, 20, 19, 55, 0)));
        Assert.True(ParticipantPanel.CheckInOpen(f, new DateTime(2027, 9, 22, 7, 54, 0)));
        Assert.False(ParticipantPanel.CheckInOpen(f, new DateTime(2027, 9, 22, 7, 55, 0)));
    }

    [Fact]
    public void Days_until_trip_counts_from_today_only_for_upcoming_trips()
    {
        var t = Faroe(out var me);
        Assert.Equal(255, ParticipantPanel.For(t, me, Today).DaysUntil);
        Assert.Equal(1, ParticipantPanel.For(t, me, new DateOnly(2027, 9, 21)).DaysUntil);
        Assert.Null(ParticipantPanel.For(t, me, new DateOnly(2027, 9, 22)).DaysUntil);   // dzień wylotu = wyjazd trwa
        Assert.Null(ParticipantPanel.For(t, me, new DateOnly(2027, 9, 23)).DaysUntil);   // trwa
    }

    [Fact]
    public void Next_departure_skips_connections_and_flights_already_gone()
    {
        var t = Faroe(out var me);
        Assert.Equal("LO 481", ParticipantPanel.For(t, me, Today).NextDeparture?.Flight.Number);
        // po wylocie z Warszawy przesiadka w Oslo nie jest „wylotem” – brak kolejnego wylotu
        Assert.Null(ParticipantPanel.For(t, me, new DateOnly(2027, 9, 22), new DateTime(2027, 9, 22, 8, 0, 0)).NextDeparture);
        var p = ParticipantPanel.For(t, me, new DateOnly(2027, 9, 20), new DateTime(2027, 9, 21, 9, 0, 0));
        Assert.True(p.Flights[0].CheckInOpen);
    }
}
