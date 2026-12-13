using Domain;
using Xunit;

public class CostPaymentTests
{
    static readonly DateOnly Day = new(2027, 1, 10);
    static CostPayment Pay(decimal amount) => new() { Amount = amount, PaidOn = Day };

    [Fact]
    public void Unpaid_cost_has_everything_to_pay()
    {
        var t = new Trip { EurRate = 4.25m, PlannedPayers = 3 };
        var c = new Cost { Amount = 456 };
        t.Costs.Add(c);
        Assert.Equal(new CostBalance(456, 0, 456, 0, 456), TripCalculator.CostBalance(c, t));
        Assert.False(TripCalculator.CostBalance(c, t).FullyPaid);
    }

    [Fact]
    public void Partial_payments_in_euro_are_converted_with_trip_rate()
    {
        // Hotel 1362 €, zaliczka 408,60 € przy kursie 4,25: zostaje 953,40 € = 5788,50 − 1736,55 zł.
        var t = new Trip { EurRate = 4.25m, PlannedPayers = 3 };
        var c = new Cost { Amount = 1362, InEur = true, Payments = [Pay(408.60m)] };
        t.Costs.Add(c);
        var b = TripCalculator.CostBalance(c, t);
        Assert.Equal((1362m, 408.60m, 953.40m), (b.Total, b.Paid, b.Remaining));
        Assert.Equal((1736.55m, 4051.95m), (b.PaidPln, b.RemainingPln));
    }

    [Fact]
    public void Several_payments_add_up_and_full_payment_leaves_nothing()
    {
        var t = new Trip { PlannedPayers = 2 };
        var c = new Cost { Amount = 1000, Payments = [Pay(300), Pay(700)] };
        t.Costs.Add(c);
        var b = TripCalculator.CostBalance(c, t);
        Assert.True(b.FullyPaid);
        Assert.Equal((1000m, 0m, 1000m, 0m), (b.Paid, b.Remaining, b.PaidPln, b.RemainingPln));
    }

    [Fact]
    public void Full_payment_in_euro_leaves_no_grosz_from_rounding()
    {
        // 0,01 € × 4,25 → zaokrąglenia nie mogą zostawić „0,01 zł do zapłaty”.
        var t = new Trip { EurRate = 4.2549m, PlannedPayers = 1 };
        var c = new Cost { Amount = 100.01m, InEur = true, Payments = [Pay(50), Pay(50.01m)] };
        t.Costs.Add(c);
        Assert.Equal(0, TripCalculator.CostBalance(c, t).RemainingPln);
    }

    [Fact]
    public void Per_person_cost_is_paid_for_all_people()
    {
        // 8 płacących + 2 organizatorów: 100 zł za osobę = 1000 zł.
        var t = new Trip { Organized = true, PlannedPayers = 8, Organizers = 2 };
        var c = new Cost { Amount = 100, PerPerson = true, Payments = [Pay(400)] };
        t.Costs.Add(c);
        var b = TripCalculator.CostBalance(c, t);
        Assert.Equal((1000m, 400m, 600m, 600m), (b.Total, b.Paid, b.Remaining, b.RemainingPln));
    }

    [Fact]
    public void Overpaid_cost_has_nothing_to_pay()
    {
        var t = new Trip { PlannedPayers = 1 };
        var c = new Cost { Amount = 100, Payments = [Pay(150)] };
        t.Costs.Add(c);
        Assert.Equal((0m, 0m), (TripCalculator.CostBalance(c, t).Remaining, TripCalculator.CostBalance(c, t).RemainingPln));
    }

    [Fact]
    public void Summary_shows_paid_and_to_pay_for_both_trip_kinds()
    {
        foreach (var organized in new[] { false, true })
        {
            var t = new Trip { Organized = organized, EurRate = 4.25m, PlannedPayers = 3 };
            t.Costs.Add(new Cost { Amount = 1362, InEur = true, Payments = [Pay(408.60m)] });
            t.Costs.Add(new Cost { Amount = 1040, Payments = [Pay(1040)] });
            t.Costs.Add(new Cost { Amount = 456 });
            var s = TripCalculator.Summarize(t);
            Assert.Equal(1736.55m + 1040, s.CostsPaid);
            Assert.Equal(4051.95m + 456, s.CostsToPay);
            Assert.Equal(s.TotalCost, s.CostsPaid + s.CostsToPay);
        }
    }
}
