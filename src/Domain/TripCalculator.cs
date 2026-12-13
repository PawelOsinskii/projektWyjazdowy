namespace Domain;

public record Summary(decimal TotalCost, decimal CostPerPayer, decimal Paid, decimal Outstanding, decimal ExpectedProfit);

public static class TripCalculator
{
    public static int Payers(Trip t) => Math.Max(t.PlannedPayers, t.Participants.Count);

    public static decimal TotalCost(Trip t)
    {
        var heads = Payers(t) + (t.Organized ? t.Organizers : 0);
        return t.Costs.Sum(c => c.Amount * (c.InEur ? t.EurRate : 1) * (c.PerPerson ? heads : 1));
    }

    public static Summary Summarize(Trip t)
    {
        var total = TotalCost(t);
        var payers = Payers(t);
        var unlisted = (payers - t.Participants.Count) * t.PricePerPerson;
        var expected = unlisted + t.Participants.Sum(p => p.AmountDue ?? t.PricePerPerson);
        var paid = t.Participants.Sum(p => p.Payments.Sum(x => x.Amount));
        var outstanding = unlisted + t.Participants.Sum(p =>
            Math.Max(0, (p.AmountDue ?? t.PricePerPerson) - p.Payments.Sum(x => x.Amount)));
        var perPayer = payers == 0 ? 0 : Math.Round(total / payers, 2);
        return new(total, perPayer, paid, outstanding, t.Organized ? expected - total : 0);
    }

    /// <summary>Cena od osoby zaokrąglona w górę do 10 zł.</summary>
    public static decimal SuggestPrice(Trip t, decimal targetProfit) =>
        Payers(t) == 0 ? 0 : Math.Ceiling((TotalCost(t) + targetProfit) / Payers(t) / 10) * 10;
}
