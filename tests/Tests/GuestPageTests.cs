using Domain;
using Xunit;

public class GuestPageTests
{
    static readonly DateOnly Today = new(2027, 3, 1);

    static Trip Trip(int signed, int max = 12, DateOnly? deadline = null) => new()
    {
        Name = "Belgrad", Organized = true, ShowToGuests = true, StartDate = new(2027, 6, 16), EndDate = new(2027, 6, 20), MaxPeople = max,
        SignupDeadline = deadline, Deposit = 500, DepositDue = new(2027, 3, 20),
        Participants = [.. Enumerable.Range(0, signed).Select(i => new Participant { FullName = $"P{i}" }), new Participant { FullName = "Org", Organizer = true }],
    };

    static GuestTrip Guest(Trip t) => Guests.Trips([t], Today).Single();

    [Theory]
    [InlineData(1, "Zostało 1 miejsce")]
    [InlineData(2, "Zostały 2 miejsca")]
    [InlineData(5, "Zostało 5 miejsc")]
    [InlineData(12, "Zostało 12 miejsc")]
    [InlineData(22, "Zostały 22 miejsca")]
    public void Places_text_is_polish(int n, string text) => Assert.Equal(text, Guests.PlacesText(n));

    [Fact]
    public void Availability_shows_few_places_full_and_closed()
    {
        Assert.Null(Guest(Trip(signed: 5)).Availability);
        Assert.Equal(("Zostały 2 miejsca", true), (Guest(Trip(signed: 10)).Availability, Guest(Trip(signed: 10)).Urgent));
        Assert.Equal("Brak miejsc – lista rezerwowa", Guest(Trip(signed: 12)).Availability);
        var closed = Guest(Trip(signed: 5, deadline: new(2027, 2, 28)));
        Assert.Equal(("Zapisy zakończone", (string?)null), (closed.Availability, closed.DeadlineText));
        Assert.Equal("Zapisy do 01.03.2027", Guest(Trip(signed: 5, deadline: Today)).DeadlineText);
    }

    [Fact]
    public void Deposit_and_document_texts()
    {
        var t = Trip(signed: 1);
        Assert.Equal("Zaliczka 500 zł do 20.03.2027", Guests.DepositText(t));
        t.Deposit = 1250.5m; t.DepositDue = null;
        Assert.Equal("Zaliczka 1 250,5 zł", Guests.DepositText(t).Replace(' ', ' '));
        t.Organized = false;
        Assert.Null(Guests.DepositText(t));
        t.RequiredDocument = TravelDocument.Passport;
        Assert.Equal("Potrzebny paszport", Guests.DocumentText(t));
    }

    [Fact]
    public void Lines_and_program()
    {
        Assert.Equal(["lot z bagażem", "hotel 4 noce"], Guests.Lines("- lot z bagażem\r\n\n • hotel 4 noce \n"));
        var t = Trip(signed: 1);
        t.PlanItems = [
            new() { Title = "Mecz Polska – Serbia", Date = new(2027, 6, 16), Time = new(21, 0) },
            new() { Title = "Spacer po Kalemegdanie", Date = new(2027, 6, 16), Description = "tajne szczegóły" },
            new() { Title = "Pomysł", Date = null },
        ];
        var p = Assert.Single(Guests.Program(t));
        Assert.Equal(["Spacer po Kalemegdanie", "21:00 Mecz Polska – Serbia"], p.Items);
    }
}
