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
    decimal SuggestedPrice,
    decimal CostsPaid = 0,
    decimal CostsToPay = 0);

public record ParticipantBalance(decimal Due, decimal Paid, decimal Remaining);

public record CostLine(Cost Cost, decimal UnitPln, int Multiplier, decimal TotalPln);

/// <summary>Stan opłacenia kosztu: kwoty w walucie kosztu oraz w złotych.</summary>
public record CostBalance(decimal Total, decimal Paid, decimal Remaining, decimal PaidPln, decimal RemainingPln)
{
    public bool FullyPaid => Remaining == 0;
}

public static class TripCalculator
{
    static readonly StringComparer Polish = StringComparer.Create(new CultureInfo("pl-PL"), ignoreCase: true);

    /// <summary>Płacący = max(planowana liczba płacących, liczba płacących uczestników na liście).</summary>
    public static int Payers(Trip t) => Math.Max(t.PlannedPayers, t.Organized ? ListedPayers(t) : 0);

    /// <summary>Uczestnicy na liście, którzy płacą (bez organizatorów i ich rodziny).</summary>
    public static int ListedPayers(Trip t) => t.Participants.Count(p => !p.Organizer);

    /// <summary>Organizatorzy = max(liczba z ustawień, organizatorzy na liście uczestników).</summary>
    public static int Organizers(Trip t) => t.Organized ? Math.Max(t.Organizers, t.Participants.Count(p => p.Organizer)) : 0;

    /// <summary>Wszystkie osoby: płacący + organizatorzy (ci jadą, ale nie płacą).</summary>
    public static int People(Trip t) => Payers(t) + Organizers(t);

    /// <summary>Kwota kosztu w złotych za jedną sztukę (waluta po kursie wyjazdu, zaokrąglone do grosza; bez kursu – 0).</summary>
    public static decimal UnitPln(Cost c, Trip t) => ToPln(c.Amount, c.Currency, t);

    /// <summary>
    /// Koszt w budżecie: część opłacona po kwotach faktycznie zapłaconych w zł (nie zmienia się z kursem),
    /// nieopłacona reszta po bieżącym kursie wyjazdu.
    /// </summary>
    public static CostLine Line(Cost c, Trip t)
    {
        var unit = UnitPln(c, t);
        var mult = c.PerPerson ? People(t) : 1;
        if (c.Currency == Currencies.Pln) return new(c, unit, mult, unit * mult);
        var b = CostBalance(c, t);
        return new(c, unit, mult, b.PaidPln + b.RemainingPln);
    }

    /// <summary>Wpłata na koszt w złotych: przy koszcie w zł = kwota, w obcej walucie = ile faktycznie zapłacono w zł.</summary>
    public static decimal PaymentPln(CostPayment p, Cost c) => c.Currency == Currencies.Pln ? p.Amount : p.AmountPln;

    public static decimal TotalCost(Trip t) => t.Costs.Sum(c => Line(c, t).TotalPln);

    /// <summary>Kwota w złotych (waluta po kursie wyjazdu, do grosza). Waluta bez kursu liczy się jako 0 zł.</summary>
    public static decimal ToPln(decimal amount, string currency, Trip t) =>
        currency == Currencies.Pln ? amount : Math.Round(amount * (Currencies.RateOf(t, currency) ?? 0), 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Opłacenie kosztu: do zapłaty = max(0, kwota kosztu (× osoby przy „za osobę”) − suma wpłat), w walucie kosztu.
    /// W złotych: opłacone = suma kwot faktycznie zapłaconych w zł, zostało = reszta po bieżącym kursie wyjazdu.
    /// </summary>
    public static CostBalance CostBalance(Cost c, Trip t)
    {
        var total = c.Amount * (c.PerPerson ? People(t) : 1);
        var paid = c.Payments.Sum(p => p.Amount);
        var remaining = Math.Max(0, total - paid);
        var paidPln = c.Payments.Sum(p => PaymentPln(p, c));
        return new(total, paid, remaining, paidPln, ToPln(remaining, c.Currency, t));
    }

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
    public static ParticipantBalance Balance(Participant p, Trip t) => Balance(p, t, t.PricePerPerson, false);

    /// <summary>Bilans przy cenie <paramref name="price"/>; overrideIndividual – kwoty indywidualne też zastąpione ceną.</summary>
    public static ParticipantBalance Balance(Participant p, Trip t, decimal price, bool overrideIndividual)
    {
        var due = p.Organizer ? 0 : (overrideIndividual ? null : p.AmountDue) ?? price;
        var paid = p.Payments.Sum(x => x.Amount);
        return new(due, paid, Math.Max(0, due - paid));
    }

    public static Summary Summarize(Trip t) => Summarize(t, t.PricePerPerson, false);

    /// <summary>Podsumowanie „co by było, gdyby” cena od osoby wynosiła <paramref name="price"/> (niczego nie zmienia).</summary>
    public static Summary Summarize(Trip t, decimal price, bool overrideIndividual)
    {
        var total = TotalCost(t);
        var payers = Payers(t);
        var perPayer = payers == 0 ? 0 : Math.Round(total / payers, 2, MidpointRounding.AwayFromZero);
        var costBalances = t.Costs.Select(c => CostBalance(c, t)).ToList();
        var costsPaid = costBalances.Sum(b => b.PaidPln);
        var costsToPay = costBalances.Sum(b => b.RemainingPln);
        if (!t.Organized)
            return new(payers, People(t), total, perPayer, 0, 0, 0, 0, 0, 0, costsPaid, costsToPay);

        // Miejsca jeszcze bez nazwiska liczone są po cenie od osoby.
        var unlisted = (payers - ListedPayers(t)) * price;
        var balances = t.Participants.Select(p => Balance(p, t, price, overrideIndividual)).ToList();
        var expected = unlisted + balances.Sum(b => b.Due);
        var paid = balances.Sum(b => b.Paid);
        var outstanding = unlisted + balances.Sum(b => b.Remaining);
        return new(payers, People(t), total, perPayer, expected, paid, outstanding,
            ProfitToday: paid - total,
            ProfitAtFullPayment: expected - total,
            SuggestedPrice: SuggestPrice(t, t.TargetProfit),
            CostsPaid: costsPaid,
            CostsToPay: costsToPay);
    }

    /// <summary>Płacący z własną kwotą do zapłaty (inną niż cena wyjazdu).</summary>
    public static int IndividualAmounts(Trip t) => t.Participants.Count(p => !p.Organizer && p.AmountDue is not null);

    /// <summary>„Ustaw dla wszystkich”: nowa cena od osoby; overrideIndividual – kwoty indywidualne usuwane (obowiązuje cena).</summary>
    public static void SetPriceForAll(Trip t, decimal price, bool overrideIndividual)
    {
        t.PricePerPerson = price;
        if (overrideIndividual)
            foreach (var p in t.Participants.Where(p => !p.Organizer)) p.AmountDue = null;
    }

    /// <summary>Sugerowana cena = (koszty + zakładany zysk) / płacący, w górę do 10 zł.</summary>
    public static decimal SuggestPrice(Trip t, decimal targetProfit) =>
        Payers(t) == 0 ? 0 : Math.Max(0, Math.Ceiling((TotalCost(t) + targetProfit) / Payers(t) / 10) * 10);
}
