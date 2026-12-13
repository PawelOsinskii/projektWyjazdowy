using Domain;
using Xunit;

public class TripCalculatorTests
{
    // 8 płacących + 2 organizatorów, cena 700 zł, jeden koszt grupowy 4000 zł.
    static Trip Sample() => new()
    {
        Organized = true, PlannedPayers = 8, Organizers = 2, PricePerPerson = 700,
        Costs = [new() { Amount = 4000 }]
    };

    static Participant Person(decimal? due = null, params decimal[] payments) =>
        new() { AmountDue = due, Payments = payments.Select(a => new Payment { Amount = a }).ToList() };

    // --- Płacący i osoby ---

    [Fact]
    public void Organizers_do_not_share_costs()
    {
        var s = TripCalculator.Summarize(Sample());
        Assert.Equal(8, s.Payers);
        Assert.Equal(10, s.People);
        Assert.Equal(500, s.CostPerPayer);
    }

    [Fact]
    public void Payers_is_the_larger_of_planned_and_listed()
    {
        var t = Sample();
        t.PlannedPayers = 2;
        t.Participants = [Person(), Person(), Person()];
        Assert.Equal(3, TripCalculator.Payers(t));
    }

    [Fact]
    public void Family_trip_ignores_organizers_and_participants()
    {
        var t = new Trip { Organized = false, PlannedPayers = 4, Organizers = 2, Participants = [Person(), Person(), Person(), Person(), Person()] };
        Assert.Equal(4, TripCalculator.Payers(t));
        Assert.Equal(4, TripCalculator.People(t));
    }

    // --- Koszty ---

    [Fact]
    public void Per_person_cost_is_multiplied_by_everyone_including_organizers()
    {
        var t = Sample();
        t.Costs = [new() { Amount = 100, PerPerson = true }];
        Assert.Equal(1000, TripCalculator.TotalCost(t));
    }

    [Fact]
    public void Group_cost_counts_once()
    {
        var t = Sample();
        t.Costs = [new() { Amount = 100 }, new() { Amount = 50 }];
        Assert.Equal(150, TripCalculator.TotalCost(t));
    }

    [Fact]
    public void Per_person_eur_cost_counts_everyone()
    {
        var t = Sample();
        t.EurRate = 4.30m;
        t.Costs = [new() { Amount = 100, InEur = true, PerPerson = true }];
        Assert.Equal(4300, TripCalculator.TotalCost(t));
    }

    [Fact]
    public void Eur_is_converted_with_trip_rate_and_rounded_to_grosz_per_unit()
    {
        var t = new Trip { PlannedPayers = 3, EurRate = 4.3051m, Costs = [new() { Amount = 33.33m, InEur = true, PerPerson = true }] };
        var line = TripCalculator.Line(t.Costs[0], t);
        Assert.Equal(143.49m, line.UnitPln);   // 33,33 × 4,3051 = 143,488983
        Assert.Equal(3, line.Multiplier);
        Assert.Equal(430.47m, line.TotalPln);
    }

    [Fact]
    public void Family_trip_cost_per_person()
    {
        var t = new Trip { Organized = false, PlannedPayers = 3, Costs = [new() { Amount = 1000 }] };
        var s = TripCalculator.Summarize(t);
        Assert.Equal(1000, s.TotalCost);
        Assert.Equal(333.33m, s.CostPerPayer);
    }

    // --- Uczestnicy i wpłaty ---

    [Fact]
    public void Participant_without_individual_amount_pays_trip_price()
    {
        var b = TripCalculator.Balance(Person(null, 100), Sample());
        Assert.Equal(new ParticipantBalance(700, 100, 600), b);
    }

    [Fact]
    public void Participant_individual_amount_overrides_trip_price()
    {
        var b = TripCalculator.Balance(Person(550, 100, 50), Sample());
        Assert.Equal(new ParticipantBalance(550, 150, 400), b);
    }

    [Fact]
    public void Overpayment_does_not_make_remaining_negative()
    {
        var b = TripCalculator.Balance(Person(500, 300, 300), Sample());
        Assert.Equal(0, b.Remaining);
        Assert.Equal(600, b.Paid);
    }

    [Fact]
    public void Individual_amount_and_payments_are_respected()
    {
        var t = Sample();
        t.Participants = [Person(600, 200)];
        var s = TripCalculator.Summarize(t);
        Assert.Equal(5500, s.ExpectedIncome);          // 7 × 700 + 600
        Assert.Equal(5300, s.Outstanding);             // 7 × 700 (wolne miejsca) + 400
        Assert.Equal(1500, s.ProfitAtFullPayment);
    }

    // --- Zysk ---

    [Fact]
    public void Profit_today_is_payments_minus_costs()
    {
        var t = Sample();
        t.Participants = [Person(null, 700), Person(null, 700, 100)];
        Assert.Equal(1500 - 4000, TripCalculator.Summarize(t).ProfitToday);
    }

    [Fact]
    public void Profit_at_full_payment_is_amounts_due_minus_costs()
    {
        var s = TripCalculator.Summarize(Sample());
        Assert.Equal(8 * 700 - 4000, s.ProfitAtFullPayment);
    }

    [Fact]
    public void Family_trip_has_no_income_or_profit()
    {
        var t = Sample();
        t.Organized = false;
        var s = TripCalculator.Summarize(t);
        Assert.Equal(0, s.ExpectedIncome);
        Assert.Equal(0, s.Outstanding);
        Assert.Equal(0, s.ProfitAtFullPayment);
        Assert.Equal(0, s.ProfitToday);
        Assert.Equal(0, s.SuggestedPrice);
    }

    // --- Sugerowana cena ---

    [Fact]
    public void Price_is_rounded_up_to_ten() =>
        Assert.Equal(630, TripCalculator.SuggestPrice(Sample(), 1001));

    [Fact]
    public void Price_already_multiple_of_ten_is_not_raised() =>
        Assert.Equal(500, TripCalculator.SuggestPrice(Sample(), 0));

    [Fact]
    public void Summary_suggests_price_from_target_profit()
    {
        var t = Sample();
        t.TargetProfit = 800;
        Assert.Equal(600, TripCalculator.Summarize(t).SuggestedPrice);
    }

    [Fact]
    public void No_payers_does_not_divide_by_zero()
    {
        Assert.Equal(0, TripCalculator.SuggestPrice(new Trip(), 100));
        Assert.Equal(0, TripCalculator.Summarize(new Trip { Costs = [new() { Amount = 10 }] }).CostPerPayer);
    }

    // --- Sortowanie ---

    [Fact]
    public void Costs_are_sorted_by_category_order_then_name()
    {
        var custom = new CostCategory { Name = "Sprzęt" };
        var cats = CostCategory.Defaults.Append(custom).ToList();
        Guid Id(string name) => cats.Single(c => c.Name == name).Id;
        var t = new Trip
        {
            Costs =
            [
                new() { Name = "Różne", CategoryId = CostCategory.OtherId },
                new() { Name = "Wypożyczenie nart", CategoryId = custom.Id },
                new() { Name = "Hotel", CategoryId = Id("Nocleg") },
                new() { Name = "Lot dla Andrzeja", CategoryId = Id("Loty") },
                new() { Name = "Lot dla Ani", CategoryId = Id("Loty") },
            ]
        };
        Assert.Equal(
            ["Lot dla Andrzeja", "Lot dla Ani", "Hotel", "Wypożyczenie nart", "Różne"],
            TripCalculator.SortedCosts(t, cats).Select(l => l.Cost.Name));
    }

    [Fact]
    public void Custom_categories_go_before_other_alphabetically()
    {
        var cats = CostCategory.Defaults.Concat([new CostCategory { Name = "Żagle" }, new CostCategory { Name = "Sprzęt" }]);
        var names = TripCalculator.SortCategories(cats).Select(c => c.Name).ToList();
        Assert.Equal("Loty", names[0]);
        Assert.Equal(["Sprzęt", "Żagle", "Inne"], names[^3..]);
    }
}
