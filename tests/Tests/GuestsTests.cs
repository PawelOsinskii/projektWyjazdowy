using Domain;
using Xunit;

/// <summary>Strona gościa i kwota do dopłaty w panelu uczestnika.</summary>
public class GuestsTests
{
    static readonly DateOnly Today = new(2027, 1, 10);

    static Trip Trip(string name, DateOnly start, bool organized = true, bool show = true) => new()
    {
        Name = name, Organized = organized, ShowToGuests = show, StartDate = start, EndDate = start.AddDays(3),
        PricePerPerson = 2000, PlannedPayers = 10,
    };

    [Fact]
    public void Guest_sees_only_upcoming_organized_trips_marked_for_guests_nearest_first()
    {
        var later = Trip("Belgrad", new(2027, 6, 16));
        var sooner = Trip("Madryt", new(2027, 2, 19));
        var hidden = Trip("Ukryty", new(2027, 3, 1), show: false);
        var family = Trip("Rodzinny", new(2027, 3, 1), organized: false);
        var past = Trip("Był", new(2026, 12, 1));
        var list = Guests.Trips([later, sooner, hidden, family, past], Today);
        Assert.Equal(["Madryt", "Belgrad"], list.Select(x => x.Trip.Name));
        Assert.Equal(40, list[0].DaysUntil);
    }

    [Fact]
    public void Signed_counts_participants_without_organizers_and_shows_limit()
    {
        var t = Trip("Belgrad", new(2027, 6, 16));
        t.MaxPeople = 3;
        t.Participants = [new(), new(), new() { Organizer = true }, new()];
        var g = Guests.Trips([t], Today).Single();
        Assert.Equal(3, g.Signed);
        Assert.Equal(3, g.MaxPeople);
        Assert.True(g.Full);
    }

    [Fact]
    public void Guest_price_is_separate_from_budget_price_and_hotels_give_cities()
    {
        var t = Trip("Belgrad", new(2027, 6, 16));
        Assert.Null(Guests.Trips([t], Today).Single().Price);       // bez ceny dla gości – nie pokazujemy ceny budżetu
        t.GuestPrice = 2500;
        t.Hotels = [new() { Name = "Nobel Gallery Hotel", City = "Belgrad" }, new() { Name = "Hotel Leskovac", City = "belgrad" }];
        var g = Guests.Trips([t], Today).Single();
        Assert.Equal(2500, g.Price);
        Assert.Equal("belgrad", Assert.Single(g.Cities), ignoreCase: true);   // to samo miasto raz
        Assert.Equal(2, g.Hotels.Count);
    }

    [Fact]
    public void New_trip_has_default_limit_of_20() => Assert.Equal(20, new Trip().MaxPeople);

    [Fact]
    public void Panel_payment_is_to_be_confirmed_until_budget_is_confirmed()
    {
        var t = Trip("Belgrad", new(2027, 6, 16));
        var me = new Participant { AmountDue = 1300, Payments = [new() { Amount = 900 }] };
        t.Participants = [me];
        Assert.Equal(new PanelPayment(false, null, null), Guests.Payment(me, t));
        t.BudgetConfirmed = true;
        Assert.Equal(new PanelPayment(true, 400, 900), Guests.Payment(me, t));
        me.Payments.Add(new() { Amount = 600 });
        Assert.Equal(0, Guests.Payment(me, t)!.Remaining);         // nadpłata – dopłata nie spada poniżej zera
    }

    [Fact]
    public void Organizer_and_family_trip_have_no_payment_line()
    {
        var t = Trip("Belgrad", new(2027, 6, 16));
        t.BudgetConfirmed = true;
        Assert.Null(Guests.Payment(new Participant { Organizer = true }, t));
        var family = Trip("Rodzinny", new(2027, 3, 1), organized: false);
        family.BudgetConfirmed = true;
        Assert.Null(Guests.Payment(new Participant(), family));
    }
}
