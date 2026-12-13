using System.Globalization;

namespace Domain;

/// <summary>
/// Rezerwacja lotów (numer PNR, np. „XNDQFY”): dowolna liczba osób i lotów. Bez wybranych lotów – dotyczy wszystkich lotów
/// wyjazdu. Numer tylko dla organizatora i (w przyszłości) dla osób z rezerwacji – nie trafia na WhatsAppa ani do wydruku dla grupy.
/// </summary>
public class Booking
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Code { get; set; } = "";
    public string Note { get; set; } = "";
    public List<Participant> Participants { get; set; } = [];
    public List<Flight> Flights { get; set; } = [];
}

public static class Bookings
{
    static readonly StringComparer Polish = StringComparer.Create(new CultureInfo("pl-PL"), ignoreCase: true);

    /// <summary>Numer rezerwacji: bez spacji, wielkie litery.</summary>
    public static string Normalize(string? code) => new string((code ?? "").Where(c => !char.IsWhiteSpace(c)).ToArray()).ToUpperInvariant();

    public static IEnumerable<Booking> Sorted(Trip t) => t.Bookings.OrderBy(b => b.Code, StringComparer.Ordinal);

    public static bool Covers(Booking b, Flight f) => b.Flights.Count == 0 || b.Flights.Any(x => x.Id == f.Id);

    /// <summary>Rezerwacje obejmujące lot.</summary>
    public static IEnumerable<Booking> ForFlight(Trip t, Flight f) => Sorted(t).Where(b => Covers(b, f));

    /// <summary>Rezerwacje uczestnika.</summary>
    public static IEnumerable<Booking> ForParticipant(Trip t, Participant p) => Sorted(t).Where(b => b.Participants.Any(x => x.Id == p.Id));

    /// <summary>
    /// Numer rezerwacji wpisany przy uczestniku: osoba trafia do rezerwacji o tym numerze (nowa – na wszystkie loty)
    /// i wypada z pozostałych; rezerwacja bez osób znika. Pusty numer – osoba bez rezerwacji.
    /// </summary>
    public static void Assign(Trip t, Participant p, string? code)
    {
        var normalized = Normalize(code);
        foreach (var b in t.Bookings.Where(b => b.Code != normalized && b.Participants.Contains(p)).ToList())
        {
            b.Participants.Remove(p);
            if (b.Participants.Count == 0) t.Bookings.Remove(b);
        }
        if (normalized.Length == 0) return;
        var booking = t.Bookings.FirstOrDefault(b => b.Code == normalized);
        if (booking is null)
        {
            booking = new Booking { Code = normalized };
            t.Bookings.Add(booking);
        }
        if (!booking.Participants.Contains(p)) booking.Participants.Add(p);
    }

    /// <summary>
    /// Lecący bez rezerwacji na ten lot – podpowiedź tylko, gdy wyjazd używa rezerwacji (inaczej każdy lot byłby „bez rezerwacji”).
    /// </summary>
    public static IEnumerable<Participant> MissingOn(Trip t, Flight f) =>
        t.Bookings.Count == 0 ? []
        : TripPlan.Passengers(t, f).Where(p => !ForFlight(t, f).Any(b => b.Participants.Any(x => x.Id == p.Id)))
            .OrderBy(p => p.FullName, Polish);
}
