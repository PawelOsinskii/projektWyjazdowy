using System.Globalization;
using System.Text;

namespace Domain;

/// <summary>Stan opłacenia kosztu względem terminu.</summary>
public enum CostPayState
{
    /// <summary>Opłacony w całości.</summary>
    Paid,
    /// <summary>Płatność automatyczna, której termin minął – trzeba potwierdzić, że karta pobrała opłatę.</summary>
    AwaitingConfirmation,
    /// <summary>Płatność ręczna po terminie.</summary>
    Overdue,
    /// <summary>Płatność automatyczna zaplanowana na przyszłość.</summary>
    AutoScheduled,
    /// <summary>Płatność ręczna z terminem (dziś lub później).</summary>
    Due,
    /// <summary>Do zapłaty, bez terminu.</summary>
    NoDate,
}

/// <summary>Grupy listy „Do opłacenia”.</summary>
public enum ToPayGroup { Attention, Soon, Later, NoDate }

public record ToPayItem(Cost Cost, CostBalance Balance, CostPayState State, ToPayGroup Group);

public record ToPayList(IReadOnlyList<ToPayItem> Items, decimal AutoPln, decimal ManualPln)
{
    public decimal TotalPln => AutoPln + ManualPln;
}

public static class CostSchedule
{
    /// <summary>„Najbliższe” = termin w ciągu tylu dni od dziś.</summary>
    public const int SoonDays = 30;

    static readonly CultureInfo Pl = new("pl-PL");

    /// <summary>
    /// Stan kosztu: opłacony; płatność automatyczna po terminie – do potwierdzenia (nie oznaczamy sami jako opłaconej,
    /// bo karta mogła zostać odrzucona); ręczna po terminie – zaległa; inaczej zaplanowana / z terminem / bez terminu.
    /// </summary>
    public static CostPayState State(Cost c, Trip t, DateOnly today)
    {
        if (TripCalculator.CostBalance(c, t).FullyPaid) return CostPayState.Paid;
        if (c.DueDate is not { } due) return CostPayState.NoDate;
        if (c.AutoPay) return due <= today ? CostPayState.AwaitingConfirmation : CostPayState.AutoScheduled;
        return due < today ? CostPayState.Overdue : CostPayState.Due;
    }

    public static ToPayGroup Group(CostPayState state, DateOnly? due, DateOnly today) => state switch
    {
        CostPayState.AwaitingConfirmation or CostPayState.Overdue => ToPayGroup.Attention,
        CostPayState.NoDate => ToPayGroup.NoDate,
        _ => due!.Value <= today.AddDays(SoonDays) ? ToPayGroup.Soon : ToPayGroup.Later,
    };

    /// <summary>
    /// Nieopłacone koszty: najpierw wymagające uwagi, potem wg terminu (najbliższe pierwsze), bez terminu na końcu.
    /// Sumy w zł: pobierze się automatycznie (zaplanowane w przyszłości) oraz do zapłacenia ręcznie (cała reszta,
    /// także płatności automatyczne czekające na potwierdzenie).
    /// </summary>
    public static ToPayList ToPay(Trip t, DateOnly today)
    {
        var items = t.Costs
            .Select(c => (c, b: TripCalculator.CostBalance(c, t), s: State(c, t, today)))
            .Where(x => x.s != CostPayState.Paid)
            .Select(x => new ToPayItem(x.c, x.b, x.s, Group(x.s, x.c.DueDate, today)))
            .OrderBy(i => i.Group).ThenBy(i => i.Cost.DueDate ?? DateOnly.MaxValue)
            .ThenBy(i => i.Cost.Name, StringComparer.Create(Pl, true))
            .ToList();
        var auto = items.Where(i => i.State == CostPayState.AutoScheduled).Sum(i => i.Balance.RemainingPln);
        return new(items, auto, items.Sum(i => i.Balance.RemainingPln) - auto);
    }

    public static string GroupTitle(ToPayGroup g) => g switch
    {
        ToPayGroup.Attention => "Wymaga uwagi",
        ToPayGroup.Soon => $"Najbliższe {SoonDays} dni",
        ToPayGroup.Later => "Później",
        _ => "Bez terminu",
    };

    /// <summary>Opis stanu, np. „karta pobierze 15.01.2027” albo „po terminie (zapłać do 20.01.2027)”.</summary>
    public static string StateText(ToPayItem i)
    {
        var due = i.Cost.DueDate?.ToString("dd.MM.yyyy", Pl);
        return i.State switch
        {
            CostPayState.AwaitingConfirmation => $"karta miała pobrać {due} – potwierdź",
            CostPayState.Overdue => $"po terminie (zapłać do {due})",
            CostPayState.AutoScheduled => $"karta pobierze {due}",
            CostPayState.Due => $"zapłać do {due}",
            _ => "bez terminu",
        };
    }

    static string Money(decimal v, bool inEur) => v.ToString("N2", Pl) + (inEur ? " €" : " zł");

    /// <summary>Lista do skopiowania (WhatsApp, notatki) – pogrupowana, z sumami.</summary>
    public static string Text(Trip t, DateOnly today)
    {
        var list = ToPay(t, today);
        var sb = new StringBuilder($"💳 *Do opłacenia – {t.Name}*\n");
        if (list.Items.Count == 0) return sb.Append("\nWszystko opłacone ✓").ToString();
        foreach (var g in list.Items.GroupBy(i => i.Group))
        {
            sb.Append($"\n*{GroupTitle(g.Key)}*\n");
            foreach (var i in g)
            {
                var amount = Money(i.Balance.Remaining, i.Cost.InEur);
                if (i.Cost.InEur) amount += $" ({Money(i.Balance.RemainingPln, false)})";
                sb.Append(i.State == CostPayState.NoDate
                    ? $"• {i.Cost.Name}: {amount}\n"
                    : $"• {i.Cost.Name}: {amount} – {StateText(i)}\n");
            }
        }
        sb.Append($"\nRazem do opłacenia: {Money(list.TotalPln, false)}\n");
        if (list.AutoPln > 0)
            sb.Append($"w tym pobierze się automatycznie: {Money(list.AutoPln, false)}\n");
        return sb.ToString().TrimEnd();
    }

    /// <summary>
    /// CSV dla Excela / Arkuszy Google w polskich ustawieniach: separator „;”, przecinek w kwotach,
    /// pola z cudzysłowem w razie potrzeby. Kodowanie (UTF-8 z BOM) ustawia API.
    /// </summary>
    public static string Csv(Trip t, IEnumerable<CostCategory> categories, DateOnly today)
    {
        var names = categories.ToDictionary(c => c.Id, c => c.Name);
        var sb = new StringBuilder();
        void Row(params string[] cells) => sb.Append(string.Join(';', cells.Select(Quote))).Append("\r\n");
        string Num(decimal v) => v.ToString("0.00", Pl);
        Row("Grupa", "Rodzaj", "Nazwa", "Waluta", "Kwota", "Opłacono", "Zostało", "Zostało (zł)", "Termin", "Płatność automatyczna", "Stan");
        foreach (var i in ToPay(t, today).Items)
            Row(GroupTitle(i.Group), names.GetValueOrDefault(i.Cost.CategoryId, ""), i.Cost.Name, i.Cost.InEur ? "EUR" : "PLN",
                Num(i.Balance.Total), Num(i.Balance.Paid), Num(i.Balance.Remaining), Num(i.Balance.RemainingPln),
                i.Cost.DueDate?.ToString("yyyy-MM-dd") ?? "", i.Cost.AutoPay ? "tak" : "nie", StateText(i));
        return sb.ToString();
    }

    static string Quote(string v) =>
        v.IndexOfAny([';', '"', '\n', '\r']) >= 0 ? '"' + v.Replace("\"", "\"\"") + '"' : v;
}
