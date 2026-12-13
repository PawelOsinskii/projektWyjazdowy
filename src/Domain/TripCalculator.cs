using System.Globalization;

namespace Domain;

public record Summary(
    int Payers,
    int People,
    decimal TotalCost,
    decimal CostPerPayer,
    decimal ExpectedIncome,
    decimal Paid,
    decimal Outstanding,
    decimal ProfitToday,
    decimal ProfitAtFullPayment,
    decimal SuggestedPrice);

public record ParticipantBalance(decimal Due, decimal Paid, decimal Remaining);

public record CostLine(Cost Cost, decimal UnitPln, int Multiplier, decimal TotalPln);

public static class TripCalculator
{
    static readonly StringComparer Polish = StringComparer.Create(new CultureInfo("pl-PL"), ignoreCase: true);

    /// <summary>Płacący = max(planowana liczba płacących, liczba uczestników na liście).</summary>
    public static int Payers(Trip t) => Math.Max(t.PlannedPayers, t.Organized ? t.Participants.Count : 0);

    /// <summary>Wszystkie osoby: płacący + organizatorzy (ci jadą, ale nie płacą).</summary>
    public static int People(Trip t) => Payers(t) + (t.Organized ? t.Organizers : 0);

    /// <summary>Kwota kosztu w złotych za jedną sztukę (euro po kursie wyjazdu, zaokrąglone do grosza).</summary>
    public static decimal UnitPln(Cost c, Trip t) =>
        c.InEur ? Math.Round(c.Amount * t.EurRate, 2, MidpointRounding.AwayFromZero) : c.Amount;

    public static CostLine Line(Cost c, Trip t)
    {
        var unit = UnitPln(c, t);
        var mult = c.PerPerson ? People(t) : 1;
        return new(c, unit, mult, unit * mult);
    }

    public static decimal TotalCost(Trip t) => t.Costs.Sum(c => Line(c, t).TotalPln);

    /// <summary>Koszty posortowane po rodzaju (kolejność słownika), potem po nazwie.</summary>
    public static IEnumerable<CostLine> SortedCosts(Trip t, IEnumerable<CostCategory> categories)
    {
        var byId = categories.ToDictionary(c => c.Id);
        CostCategory Cat(Cost c) => byId.GetValueOrDefault(c.CategoryId) ?? c.Category ?? new CostCategory { Name = "", SortOrder = int.MaxValue };
        return t.Costs
            .OrderBy(c => Cat(c).SortOrder).ThenBy(c => Cat(c).Name, Polish).ThenBy(c => c.Name, Polish)
            .Select(c => Line(c, t));
    }

    /// <summary>Słownik rodzajów w kolejności wyświetlania.</summary>
    public static IEnumerable<CostCategory> SortCategories(IEnumerable<CostCategory> categories) =>
        categories.OrderBy(c => c.SortOrder).ThenBy(c => c.Name, Polish);

    /// <summary>Uczestnik: kwota indywidualna albo cena od osoby; do zapłaty nigdy poniżej zera.</summary>
    public static ParticipantBalance Balance(Participant p, Trip t)
    {
        var due = p.AmountDue ?? t.PricePerPerson;
        var paid = p.Payments.Sum(x => x.Amount);
        return new(due, paid, Math.Max(0, due - paid));
    }

    public static Summary Summarize(Trip t)
    {
        var total = TotalCost(t);
        var payers = Payers(t);
        var perPayer = payers == 0 ? 0 : Math.Round(total / payers, 2, MidpointRounding.AwayFromZero);
        if (!t.Organized)
            return new(payers, People(t), total, perPayer, 0, 0, 0, 0, 0, 0);

        // Miejsca jeszcze bez nazwiska liczone są po cenie od osoby.
        var unlisted = (payers - t.Participants.Count) * t.PricePerPerson;
        var balances = t.Participants.Select(p => Balance(p, t)).ToList();
        var expected = unlisted + balances.Sum(b => b.Due);
        var paid = balances.Sum(b => b.Paid);
        var outstanding = unlisted + balances.Sum(b => b.Remaining);
        return new(payers, People(t), total, perPayer, expected, paid, outstanding,
            ProfitToday: paid - total,
            ProfitAtFullPayment: expected - total,
            SuggestedPrice: SuggestPrice(t, t.TargetProfit));
    }

    /// <summary>Sugerowana cena = (koszty + zakładany zysk) / płacący, w górę do 10 zł.</summary>
    public static decimal SuggestPrice(Trip t, decimal targetProfit) =>
        Payers(t) == 0 ? 0 : Math.Max(0, Math.Ceiling((TotalCost(t) + targetProfit) / Payers(t) / 10) * 10);
}
