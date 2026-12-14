namespace Domain;

/// <summary>Wyjazd na stronie gościa: bez imion, lotów, kosztów i budżetu – tylko to, co pomaga się zdecydować.</summary>
public record GuestTrip(Trip Trip, TripPeriod Period, int? DaysUntil, IReadOnlyList<string> Cities, IReadOnlyList<string> Hotels,
    decimal? Price, int Signed, int MaxPeople, bool SignupClosed = false)
{
    public bool Full => Signed >= MaxPeople;
    public int PlacesLeft => Math.Max(0, MaxPeople - Signed);

    /// <summary>„Brak miejsc – lista rezerwowa”, „Zapisy zakończone”, „Zostały 2 miejsca” (gdy najwyżej 3) albo null.</summary>
    public string? Availability =>
        Full ? "Brak miejsc – lista rezerwowa"
        : SignupClosed ? "Zapisy zakończone"
        : PlacesLeft <= Guests.FewPlaces ? Guests.PlacesText(PlacesLeft)
        : null;

    /// <summary>Wyróżnić na czerwono (mało miejsc, brak miejsc, zapisy zamknięte).</summary>
    public bool Urgent => Availability is not null;

    /// <summary>„Zapisy do 15.03.2027” (do dnia zamknięcia).</summary>
    public string? DeadlineText => Trip.SignupDeadline is { } d && !SignupClosed ? $"Zapisy do {d:dd.MM.yyyy}" : null;

    public string? DepositText => Guests.DepositText(Trip);
}

/// <summary>Dzień programu dla gości: tylko godziny i tytuły punktów (bez opisów, lotów i kosztów).</summary>
public record GuestDay(DateOnly Date, IReadOnlyList<string> Items);

/// <summary>Kwota w panelu uczestnika: przed potwierdzeniem budżetu „do potwierdzenia”, potem jego dopłata i wpłaty.</summary>
public record PanelPayment(bool Confirmed, decimal? Remaining, decimal? Paid);

/// <summary>Strona gościa i kwoty w panelu uczestnika.</summary>
public static class Guests
{
    public const int DefaultMaxPeople = 20;
    /// <summary>Od tylu wolnych miejsc w dół gość widzi „Zostały N miejsca”.</summary>
    public const int FewPlaces = 3;
    static readonly System.Globalization.CultureInfo Pl = new("pl-PL");

    /// <summary>„Zostało 1 miejsce”, „Zostały 2 miejsca”, „Zostało 5 miejsc” (odmiana po polsku).</summary>
    public static string PlacesText(int n) => n switch
    {
        1 => "Zostało 1 miejsce",
        _ when n % 10 is >= 2 and <= 4 && n % 100 is < 12 or > 14 => $"Zostały {n} miejsca",
        _ => $"Zostało {n} miejsc",
    };

    /// <summary>„Zaliczka 500 zł do 20.03.2027” albo null (wyjazd rodzinny / bez zaliczki).</summary>
    public static string? DepositText(Trip t) =>
        !t.Organized || t.Deposit is not > 0 ? null
        : $"Zaliczka {t.Deposit.Value.ToString("#,##0.##", Pl)} zł" + (t.DepositDue is { } d ? $" do {d:dd.MM.yyyy}" : "");

    public static string? DocumentText(Trip t) => t.RequiredDocument switch
    {
        TravelDocument.IdCard => "Wystarczy dowód osobisty",
        TravelDocument.Passport => "Potrzebny paszport",
        _ => null,
    };

    /// <summary>Pozycje listy wpisanej w polu tekstowym (jedna w linii, bez pustych, bez „- ” na początku).</summary>
    public static IReadOnlyList<string> Lines(string? text) =>
        (text ?? "").Split('\n').Select(l => l.Trim().TrimStart('-', '•', '*').Trim()).Where(l => l.Length > 0).ToList();

    /// <summary>Program dla gości: dni z planu (z datą), punkty od godziny – „21:00 Mecz Polska – Serbia”.</summary>
    public static IReadOnlyList<GuestDay> Program(Trip t) =>
        t.PlanItems.Where(i => i.Date is not null).GroupBy(i => i.Date!.Value).OrderBy(g => g.Key)
            .Select(g => new GuestDay(g.Key, g.OrderBy(i => i.Time ?? TimeOnly.MinValue).ThenBy(i => i.Order)
                .Select(i => i.Time is { } tm ? $"{tm:HH\\:mm} {i.Title.Trim()}" : i.Title.Trim()).Where(x => x.Length > 0).ToList()))
            .Where(d => d.Items.Count > 0).ToList();

    /// <summary>Zapisani = uczestnicy na liście bez organizatorów (rodzina organizatora też się nie liczy).</summary>
    public static int Signed(Trip t) => t.Participants.Count(p => !p.Organizer);

    /// <summary>Gość widzi nadchodzące i trwające wyjazdy organizowane z zaznaczonym „Pokaż gościom”, od najbliższego.</summary>
    public static IReadOnlyList<GuestTrip> Trips(IEnumerable<Trip> trips, DateOnly today) =>
        TripPeriod.Sort(trips.Where(t => t.Organized && t.ShowToGuests).Select(t => (Trip: t, Period: TripPeriod.Of(t, today)))
                .Where(x => x.Period.Status != TripStatus.Past), x => x.Period, x => x.Trip.Name)
            .Select(x => new GuestTrip(x.Trip, x.Period, ParticipantPanel.DaysUntil(x.Period, today),
                TripPlan.SortedHotels(x.Trip).Select(h => h.City.Trim()).Where(c => c.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
                TripPlan.SortedHotels(x.Trip).Select(h => h.Name.Trim()).Where(n => n.Length > 0).ToList(),
                x.Trip.GuestPrice is > 0 ? x.Trip.GuestPrice : null, Signed(x.Trip), x.Trip.MaxPeople,
                x.Trip.SignupDeadline is { } d && d < today))
            .ToList();

    /// <summary>
    /// Kwota w panelu: organizator i wyjazd rodzinny – brak (null). Budżet niepotwierdzony – tylko „do potwierdzenia”
    /// (bez liczb). Potwierdzony – jego dopłata (kwota do zapłaty − wpłaty, nie mniej niż 0) i suma jego wpłat.
    /// </summary>
    public static PanelPayment? Payment(Participant me, Trip t)
    {
        if (!t.Organized || me.Organizer) return null;
        if (!t.BudgetConfirmed) return new(false, null, null);
        var b = TripCalculator.Balance(me, t);
        return new(true, b.Remaining, b.Paid);
    }
}
