namespace Domain;

/// <summary>Wyjazd na stronie gościa: bez imion, lotów, kosztów i budżetu – tylko to, co pomaga się zdecydować.</summary>
public record GuestTrip(Trip Trip, TripPeriod Period, int? DaysUntil, IReadOnlyList<string> Cities, IReadOnlyList<string> Hotels,
    decimal? Price, int Signed, int MaxPeople)
{
    public bool Full => Signed >= MaxPeople;
}

/// <summary>Kwota w panelu uczestnika: przed potwierdzeniem budżetu „do potwierdzenia”, potem jego dopłata i wpłaty.</summary>
public record PanelPayment(bool Confirmed, decimal? Remaining, decimal? Paid);

/// <summary>Strona gościa i kwoty w panelu uczestnika.</summary>
public static class Guests
{
    public const int DefaultMaxPeople = 20;

    /// <summary>Zapisani = uczestnicy na liście bez organizatorów (rodzina organizatora też się nie liczy).</summary>
    public static int Signed(Trip t) => t.Participants.Count(p => !p.Organizer);

    /// <summary>Gość widzi nadchodzące i trwające wyjazdy organizowane z zaznaczonym „Pokaż gościom”, od najbliższego.</summary>
    public static IReadOnlyList<GuestTrip> Trips(IEnumerable<Trip> trips, DateOnly today) =>
        TripPeriod.Sort(trips.Where(t => t.Organized && t.ShowToGuests).Select(t => (Trip: t, Period: TripPeriod.Of(t, today)))
                .Where(x => x.Period.Status != TripStatus.Past), x => x.Period, x => x.Trip.Name)
            .Select(x => new GuestTrip(x.Trip, x.Period, ParticipantPanel.DaysUntil(x.Period, today),
                TripPlan.SortedHotels(x.Trip).Select(h => h.City.Trim()).Where(c => c.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
                TripPlan.SortedHotels(x.Trip).Select(h => h.Name.Trim()).Where(n => n.Length > 0).ToList(),
                x.Trip.GuestPrice is > 0 ? x.Trip.GuestPrice : null, Signed(x.Trip), x.Trip.MaxPeople))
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
