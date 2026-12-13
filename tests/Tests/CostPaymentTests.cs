using Domain;
using Xunit;

public class CostPaymentTests
{
    static readonly DateOnly Day = new(2027, 1, 10);
    static CostPayment Pay(decimal amount) => new() { Amount = amount, AmountPln = amount, PaidOn = Day };
    static CostPayment Pay(decimal amount, decimal pln) => new() { Amount = amount, AmountPln = pln, PaidOn = Day };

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
    public void Paid_part_counts_as_charged_in_pln_and_only_the_rest_follows_the_rate()
    {
        // Hotel 1362 €, zaliczka 408,60 € pobrana z karty jako 1777,41 zł (kurs banku 4,35); kurs wyjazdu 4,25.
        var t = new Trip { EurRate = 4.25m, PlannedPayers = 3 };
        var c = new Cost { Amount = 1362, InEur = true, Payments = [Pay(408.60m, 1777.41m)] };
        t.Costs.Add(c);
        var b = TripCalculator.CostBalance(c, t);
        Assert.Equal((1362m, 408.60m, 953.40m), (b.Total, b.Paid, b.Remaining));
        Assert.Equal((1777.41m, 4051.95m), (b.PaidPln, b.RemainingPln));      // 953,40 € × 4,25
        Assert.Equal(5829.36m, TripCalculator.Line(c, t).TotalPln);

        // Kurs rośnie – zmienia się tylko nieopłacona reszta.
        t.EurRate = 4.40m;
        Assert.Equal((1777.41m, 4194.96m), (TripCalculator.CostBalance(c, t).PaidPln, TripCalculator.CostBalance(c, t).RemainingPln));
        Assert.Equal(5972.37m, TripCalculator.TotalCost(t));
    }

    [Fact]
    public void Fully_paid_foreign_cost_no_longer_depends_on_rate()
    {
        var t = new Trip { EurRate = 4.25m, PlannedPayers = 2 };
        var c = new Cost { Amount = 500, InEur = true, Payments = [Pay(200, 870), Pay(300, 1290.50m)] };
        t.Costs.Add(c);
        Assert.Equal(2160.50m, TripCalculator.TotalCost(t));
        t.EurRate = 5m;
        Assert.Equal(2160.50m, TripCalculator.TotalCost(t));
        Assert.Equal(0, TripCalculator.CostBalance(c, t).RemainingPln);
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
        var c = new Cost { Amount = 100.01m, InEur = true, Payments = [Pay(50, 212.75m), Pay(50.01m, 212.79m)] };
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
            t.Costs.Add(new Cost { Amount = 1362, InEur = true, Payments = [Pay(408.60m, 1777.41m)] });
            t.Costs.Add(new Cost { Amount = 1040, Payments = [Pay(1040)] });
            t.Costs.Add(new Cost { Amount = 456 });
            var s = TripCalculator.Summarize(t);
            Assert.Equal(1777.41m + 1040, s.CostsPaid);
            Assert.Equal(4051.95m + 456, s.CostsToPay);
            Assert.Equal(s.TotalCost, s.CostsPaid + s.CostsToPay);
        }
    }
}
