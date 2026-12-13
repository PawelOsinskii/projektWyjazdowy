using Domain;
using Xunit;

public class CurrencyTests
{
    [Fact]
    public void Cost_in_any_currency_is_converted_by_trip_rate_to_the_grosz()
    {
        var t = new Trip { PlannedPayers = 6 };
        Currencies.SetRate(t, "DKK", 0.5712m, new(2027, 1, 8));
        t.Costs = [new() { Amount = 1250, Currency = "DKK", PerPerson = true }, new() { Amount = 100 }];
        var line = TripCalculator.Line(t.Costs[0], t);
        Assert.Equal(714.00m, line.UnitPln);          // 1250 × 0,5712
        Assert.Equal(4284.00m, line.TotalPln);        // × 6 osób
        Assert.Equal(4384.00m, TripCalculator.TotalCost(t));
    }

    [Fact]
    public void Currency_without_rate_counts_as_zero_and_is_reported_missing()
    {
        var t = new Trip { PlannedPayers = 1, Costs = [new() { Amount = 100, Currency = "NOK" }, new() { Amount = 5, Currency = "EUR" }] };
        t.EurRate = 4.3m;
        Assert.Equal(21.50m, TripCalculator.TotalCost(t));
        Assert.Equal(["NOK"], Currencies.Missing(t));
        Assert.Equal(["EUR", "NOK"], Currencies.Used(t));
    }

    [Fact]
    public void Payments_in_cost_currency_and_remaining_in_pln()
    {
        var t = new Trip { PlannedPayers = 1 };
        Currencies.SetRate(t, "USD", 4.0185m, null);
        var c = new Cost { Amount = 200, Currency = "USD", Payments = [new() { Amount = 50, AmountPln = 205 }] };
        t.Costs = [c];
        var b = TripCalculator.CostBalance(c, t);
        Assert.Equal((150m, 205m, 602.78m), (b.Remaining, b.PaidPln, b.RemainingPln));   // 150 × 4,0185 = 602,775
    }

    [Fact]
    public void Set_rate_replaces_existing_and_eur_shortcut_uses_rates()
    {
        var t = new Trip();
        t.EurRate = 4.25m;
        Currencies.SetRate(t, "EUR", 4.2245m, new(2027, 1, 8));
        Assert.Equal((4.2245m, (DateOnly?)new DateOnly(2027, 1, 8)), (t.Rates.Single().Rate, t.Rates.Single().NbpDate));
        Assert.Equal(4.2245m, t.EurRate);
    }

    [Theory]
    [InlineData(1234.5, "PLN", "1 234,50 zł")]
    [InlineData(953.4, "EUR", "953,40 €")]
    [InlineData(1200, "DKK", "1 200,00 DKK")]
    public void Format(decimal amount, string code, string expected) =>
        Assert.Equal(expected, Currencies.Format(amount, code).Replace(' ', ' '));

    [Fact]
    public void Old_in_eur_flag_maps_to_currency()
    {
        var c = new Cost { InEur = true };
        Assert.Equal("EUR", c.Currency);
        c.InEur = false;
        Assert.Equal("PLN", c.Currency);
    }

    [Fact]
    public void Daily_refresh_only_nbp_rates_of_trips_not_finished()
    {
        var today = new DateOnly(2027, 1, 10);
        var t = new Trip { EndDate = new(2027, 2, 1) };
        Currencies.SetRate(t, "EUR", 4.25m, new(2027, 1, 5));
        Currencies.SetRate(t, "DKK", 0.6m, null);                       // ręczny – zostaje
        Assert.Equal(["EUR"], Currencies.ToRefresh(t, today).Select(r => r.Code));

        var past = new Trip { StartDate = new(2026, 12, 1), EndDate = new(2027, 1, 9) };
        Currencies.SetRate(past, "EUR", 4.25m, new(2026, 12, 1));
        Assert.Empty(Currencies.ToRefresh(past, today));
    }
}
