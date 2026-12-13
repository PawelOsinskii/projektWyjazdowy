using Domain;
using Xunit;

public class TripCalculatorTests
{
    static Trip Sample() => new()
    {
        Organized = true, PlannedPayers = 8, Organizers = 2, PricePerPerson = 700,
        Costs = [new() { Amount = 4000 }]
    };

    [Fact]
    public void Organizers_do_not_share_costs() =>
        Assert.Equal(500, TripCalculator.Summarize(Sample()).CostPerPayer);

    [Fact]
    public void Per_person_eur_cost_counts_everyone()
    {
        var t = Sample();
        t.Costs = [new() { Amount = 100, InEur = true, PerPerson = true }];
        Assert.Equal(4300, TripCalculator.TotalCost(t));
    }

    [Fact]
    public void Individual_amount_and_payments_are_respected()
    {
        var t = Sample();
        t.Participants = [new() { AmountDue = 600, Payments = [new() { Amount = 200 }] }];
        var s = TripCalculator.Summarize(t);
        Assert.Equal(5300, s.Outstanding);
        Assert.Equal(1500, s.ExpectedProfit);
    }

    [Fact]
    public void Price_is_rounded_up_to_ten() =>
        Assert.Equal(630, TripCalculator.SuggestPrice(Sample(), 1001));

    [Fact]
    public void No_payers_does_not_divide_by_zero() =>
        Assert.Equal(0, TripCalculator.SuggestPrice(new Trip(), 100));
}
