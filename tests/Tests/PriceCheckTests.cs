using Domain;
using Xunit;

/// <summary>„Sprawdź cenę” i „Ustaw dla wszystkich”.</summary>
public class PriceCheckTests
{
    // 3 płacących na liście (jeden z kwotą indywidualną 500), planowanych 4, koszt 4000 zł, cena 700.
    static Trip Sample() => new()
    {
        Organized = true, PlannedPayers = 4, PricePerPerson = 700,
        Costs = [new() { Amount = 4000 }],
        Participants =
        [
            new() { Payments = [new() { Amount = 300 }] },
            new(),
            new() { AmountDue = 500 },
            new() { Organizer = true },
        ],
    };

    [Fact]
    public void Preview_uses_new_price_for_free_places_and_people_without_own_amount()
    {
        var t = Sample();
        var s = TripCalculator.Summarize(t, 1000, overrideIndividual: false);
        Assert.Equal(1000 + 1000 + 500 + 1000, s.ExpectedIncome);   // wolne miejsce też po nowej cenie
        Assert.Equal(3500 - 4000, s.ProfitAtFullPayment);
        Assert.Equal(300 - 4000, s.ProfitToday);                    // wpłaty się nie zmieniają
        Assert.Equal(700, t.PricePerPerson);                       // podgląd niczego nie zapisuje
        Assert.Equal(500, t.Participants[2].AmountDue);
    }

    [Fact]
    public void Preview_can_override_individual_amounts()
    {
        var s = TripCalculator.Summarize(Sample(), 1000, overrideIndividual: true);
        Assert.Equal(4000, s.ExpectedIncome);
        Assert.Equal(0, s.ProfitAtFullPayment);
    }

    [Fact]
    public void Preview_with_current_price_equals_summary()
    {
        var t = Sample();
        Assert.Equal(TripCalculator.Summarize(t), TripCalculator.Summarize(t, t.PricePerPerson, false));
    }

    [Fact]
    public void Individual_amounts_count_skips_organizers()
    {
        var t = Sample();
        t.Participants[3].AmountDue = 0;
        Assert.Equal(1, TripCalculator.IndividualAmounts(t));
    }

    [Fact]
    public void Set_price_for_all_keeps_or_clears_individual_amounts()
    {
        var keep = Sample();
        TripCalculator.SetPriceForAll(keep, 900, overrideIndividual: false);
        Assert.Equal(900, keep.PricePerPerson);
        Assert.Equal(500, keep.Participants[2].AmountDue);

        var all = Sample();
        TripCalculator.SetPriceForAll(all, 900, overrideIndividual: true);
        Assert.Null(all.Participants[2].AmountDue);
        Assert.Equal(900, TripCalculator.Balance(all.Participants[2], all).Due);
    }
}
