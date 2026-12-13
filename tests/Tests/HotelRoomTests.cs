using Domain;
using Xunit;

public class HotelRoomTests
{
    static Trip Faroe() => new()
    {
        Organized = true, PlannedPayers = 0, PricePerPerson = 4000,
        Participants =
        [
            new() { FullName = "Mariusz" }, new() { FullName = "Mati" },
            new() { FullName = "Paweł", Organizer = true }, new() { FullName = "Olga", Organizer = true },
        ],
    };

    [Fact]
    public void Organizer_participants_never_pay_and_count_as_organizers()
    {
        var t = Faroe();
        t.Costs.Add(new() { Amount = 100, PerPerson = true });
        Assert.Equal(2, TripCalculator.Payers(t));
        Assert.Equal(4, TripCalculator.People(t));
        Assert.Equal(400, TripCalculator.TotalCost(t));
        var paweł = t.Participants[2];
        paweł.AmountDue = 500;                                            // nawet z kwotą – organizator nie płaci
        Assert.Equal(new ParticipantBalance(0, 0, 0), TripCalculator.Balance(paweł, t));
        var s = TripCalculator.Summarize(t);
        Assert.Equal(8000, s.ExpectedIncome);
        Assert.Equal(200, s.CostPerPayer);

        // Wpisana liczba organizatorów wyższa niż na liście – liczy się wyższa.
        t.Organizers = 3;
        Assert.Equal(5, TripCalculator.People(t));
        // Planowani płacący: organizatorzy na liście nie zajmują miejsc płacących.
        t.PlannedPayers = 6;
        Assert.Equal(6, TripCalculator.Payers(t));
        Assert.Equal(6 * 4000, TripCalculator.Summarize(t).ExpectedIncome);
    }

    [Fact]
    public void Hotel_total_is_manual_price_or_sum_of_rooms()
    {
        var h = new Hotel { Price = 3000 };
        Assert.Equal(3000, Hotels.Total(h));
        h.Rooms = [new() { Price = 1200 }, new() { Price = 800 }, new() { Price = null }];
        Assert.Equal(2000, Hotels.Total(h));                              // pokoje zastępują cenę ręczną
        h.Rooms = [new() { Price = null }];
        Assert.Null(Hotels.Total(h));
        Assert.Null(Hotels.Total(new Hotel()));
    }

    [Fact]
    public void Room_issues_and_people_without_room()
    {
        var t = Faroe();
        var (mariusz, mati, paweł) = (t.Participants[0], t.Participants[1], t.Participants[2]);
        var h = new Hotel();
        Assert.Empty(Hotels.WithoutRoom(t, h));                           // bez pokoi – nic nie pokazujemy
        h.Rooms =
        [
            new() { Name = "Pokój 1", Beds = 3, Participants = [mariusz] },           // niepełny pokój jest w porządku
            new() { Name = "Pokój 2", Beds = 1, Participants = [mati, mariusz] },
        ];
        Assert.Equal(["Pokój 2: 2 os. na 1 miejsc", "Mariusz jest w kilku pokojach: Pokój 1, Pokój 2"], Hotels.RoomIssues(h));
        Assert.Equal(["Olga", "Paweł"], Hotels.WithoutRoom(t, h).Select(p => p.FullName));
        _ = paweł;
    }

    [Fact]
    public void Hotel_cost_follows_hotel_price()
    {
        var t = Faroe();
        var h = new Hotel { Name = "Hafnia", Price = 900, Currency = "EUR" };
        t.Hotels.Add(h);
        Assert.Null(Hotels.SyncCost(t, h));
        var c = Assert.Single(t.Costs);
        Assert.Equal((h.Id, CostCategory.NightsId, "Hafnia", 900m, "EUR", false), (c.HotelId!.Value, c.CategoryId, c.Name, c.Amount, c.Currency, c.PerPerson));

        h.Rooms = [new() { Price = 400 }, new() { Price = 350 }];
        h.Name = "Hotel Hafnia";
        Hotels.SyncCost(t, h);
        Assert.Equal((750m, "Hotel Hafnia"), (c.Amount, c.Name));

        // Z wpłatami nie da się zmienić waluty ani usunąć ceny / hotelu.
        c.Payments.Add(new() { Amount = 100, AmountPln = 430 });
        h.Currency = "DKK";
        Assert.NotNull(Hotels.SyncCost(t, h));
        h.Currency = "EUR";
        h.Rooms = [];
        h.Price = null;
        Assert.NotNull(Hotels.SyncCost(t, h));
        Assert.NotNull(Hotels.RemoveCost(t, h));

        c.Payments.Clear();
        Assert.Null(Hotels.SyncCost(t, h));
        Assert.Empty(t.Costs);
    }

    [Fact]
    public void Message_lists_rooms_with_people_without_prices()
    {
        var t = Faroe();
        t.Hotels.Add(new Hotel
        {
            Name = "Hafnia", Price = 999,
            Rooms = [new() { Name = "Pokój 1", Beds = 3, Description = "łóżko małżeńskie", Price = 1234, Participants = [t.Participants[1], t.Participants[0]] },
                     new() { Name = "Pokój 2", Beds = 2, SortOrder = 1 }],
        });
        var text = TripPlan.Message(t);
        Assert.Contains("   🛏 Pokój 1 (3-os., łóżko małżeńskie): Mariusz, Mati", text);
        Assert.Contains("   🛏 Pokój 2 (2-os.): —", text);
        Assert.DoesNotContain("1234", text);
        Assert.DoesNotContain("999", text);
    }
}
