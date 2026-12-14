using System.Globalization;

namespace Domain;

/// <summary>Lot w panelu uczestnika: jego „na lotnisku / przesiadka”, jego numery rezerwacji i strona odprawy linii.</summary>
public record PanelFlight(Flight Flight, AirportInfo Airport, IReadOnlyList<string> BookingCodes, string CheckInUrl, string AirlineName,
    DateTime CheckInOpensAt, bool CheckInOpen, FlightCheckIn? CheckIn = null, bool PassAvailable = false, bool CanUploadPass = false);

/// <summary>Pokój osoby w hotelu i współlokatorzy.</summary>
public record PanelRoom(Hotel Hotel, Room Room, IReadOnlyList<string> Roommates);

/// <summary>Wyjazd widziany przez uczestnika – bez kwot, cen, wpłat i danych innych osób poza imieniem i nazwiskiem.</summary>
public record PanelTrip(Trip Trip, Participant Me, TripPeriod Period, IReadOnlyList<PanelFlight> Flights,
    IReadOnlyList<PanelRoom> Rooms, IReadOnlyList<string> Companions, string OwnPolicy, int? DaysUntil, PanelFlight? NextDeparture);

/// <summary>Dokument w panelu: tylko rodzaj i ważność (nigdy numer).</summary>
public record PanelDocument(DocumentKind Kind, DateOnly? ExpiresOn, string? Warning);

public static class ParticipantPanel
{
    static readonly StringComparer Polish = StringComparer.Create(new CultureInfo("pl-PL"), ignoreCase: true);

    /// <summary>
    /// Data i godzina wylotu w czasie polskim (do porównań z „teraz” i otwarcia odprawy). Godzina w locie to czas lokalny
    /// lotniska – przeliczana ze strefy lotniska (<see cref="AirportZones"/>); nieznane lotnisko – bez przeliczenia.
    /// </summary>
    public static DateTime Departure(Flight f)
    {
        var local = f.DepartureDate.ToDateTime(f.DepartureTime ?? TimeOnly.MinValue);
        if (f.DepartureTime is null || AirportZones.ToUtc(local, AirportZones.Of(f.FromCode)) is not { } utc) return local;
        return AirportZones.FromUtc(utc, AirportZones.Poland) ?? local;
    }

    /// <summary>Od kiedy odprawa jest dostępna – zależy od linii (zob. <see cref="CheckIns.OpensBeforeHours"/>).</summary>
    public static DateTime CheckInOpensAt(Flight f) => CheckIns.OpensAt(f);

    /// <summary>Odprawa dostępna: od otwarcia (wg linii) do chwili wylotu.</summary>
    public static bool CheckInOpen(Flight f, DateTime now) => CheckIns.IsOpen(f, now);

    /// <summary>Ile dni do początku wyjazdu (0 = dziś); null – wyjazd trwa, minął albo nie ma dat.</summary>
    public static int? DaysUntil(TripPeriod period, DateOnly today) =>
        period.Status == TripStatus.Upcoming && period.Start is { } s ? s.DayNumber - today.DayNumber : null;

    /// <summary>Najbliższy wylot osoby: pierwszy lot, który jeszcze nie wystartował i nie jest przesiadką.</summary>
    public static PanelFlight? NextDeparture(IEnumerable<PanelFlight> flights, DateTime now) =>
        flights.FirstOrDefault(f => !f.Airport.IsConnection && Departure(f.Flight) > now);

    public static IReadOnlyList<PanelTrip> Trips(Person person, IEnumerable<Trip> trips, DateOnly today, DateTime? now = null) =>
        TripPeriod.Sort(
                trips.SelectMany(t => t.Participants.Where(p => p.PersonId == person.Id).Take(1).Select(me => For(t, me, today, now))),
                x => x.Period, x => x.Trip.Name)
            .ToList();

    /// <summary>Najbliższy wyjazd (trwający albo nadchodzący); null – brak.</summary>
    public static PanelTrip? Nearest(IReadOnlyList<PanelTrip> trips) =>
        trips.FirstOrDefault(x => x.Period.Status is TripStatus.Ongoing or TripStatus.Upcoming);

    public static PanelTrip For(Trip t, Participant me, DateOnly today, DateTime? now = null)
    {
        var at = now ?? today.ToDateTime(new TimeOnly(12, 0));
        var mine = me.Flights.ToList();
        var flights = TripPlan.SortedFlights(t).Where(f => mine.Any(x => x.Id == f.Id))
            .Select(f => new PanelFlight(f, Airport.For(f, mine),
                Bookings.ForParticipant(t, me).Where(b => Bookings.Covers(b, f)).Select(b => b.Code).ToList(),
                Airlines.CheckInUrl(f), Airlines.Name(f), CheckInOpensAt(f), CheckInOpen(f, at),
                CheckIns.Of(me, f), CheckIns.PassAvailable(t, CheckIns.Of(me, f), at), CheckIns.CanUploadPass(t, CheckIns.Of(me, f), at)))
            .ToList();
        var rooms = TripPlan.SortedHotels(t)
            .SelectMany(h => h.Rooms.Where(r => r.Participants.Any(p => p.Id == me.Id)).Take(1)
                .Select(r => new PanelRoom(h, r, r.Participants.Where(p => p.Id != me.Id).Select(p => p.FullName).Order(Polish).ToList())))
            .ToList();
        var companions = t.Participants.Where(p => p.Id != me.Id).Select(p => p.FullName).Order(Polish).ToList();
        var period = TripPeriod.Of(t, today);
        return new(t, me, period, flights, rooms, companions, me.InsurancePolicy, DaysUntil(period, today), NextDeparture(flights, at));
    }

    /// <summary>
    /// Dokumenty osoby z ostrzeżeniem: nieważny już dziś albo ważny krócej niż do powrotu z najbliższego wyjazdu.
    /// </summary>
    public static IReadOnlyList<PanelDocument> Documents(Person p, PanelTrip? nearest, DateOnly today) =>
        p.Documents.OrderBy(d => d.Kind).Select(d => new PanelDocument(d.Kind, d.ExpiresOn,
            d.ExpiresOn is not { } e ? null
            : e < today ? "dokument nieważny"
            : nearest?.Period.End is { } end && e < end ? $"wygasa przed powrotem z wyjazdu {nearest.Trip.Name}"
            : null)).ToList();
}

/// <summary>Strony odprawy online linii lotniczych (po kodzie IATA z numeru lotu); nieznana – wyszukiwanie.</summary>
public static class Airlines
{
    static readonly Dictionary<string, (string Name, string Url)> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        ["LO"] = ("LOT", "https://www.lot.com/pl/pl/odprawa-online"),
        ["FR"] = ("Ryanair", "https://www.ryanair.com/pl/pl/check-in"),
        ["RK"] = ("Ryanair UK", "https://www.ryanair.com/pl/pl/check-in"),
        ["W6"] = ("Wizz Air", "https://wizzair.com/pl-pl#/check-in"),
        ["W4"] = ("Wizz Air Malta", "https://wizzair.com/pl-pl#/check-in"),
        ["W9"] = ("Wizz Air UK", "https://wizzair.com/pl-pl#/check-in"),
        ["RC"] = ("Atlantic Airways", "https://www.atlanticairways.com/en/check-in"),
        ["SK"] = ("SAS", "https://www.flysas.com/en/check-in/"),
        ["LH"] = ("Lufthansa", "https://www.lufthansa.com/pl/pl/online-check-in"),
        ["U2"] = ("easyJet", "https://www.easyjet.com/pl/check-in"),
        ["DY"] = ("Norwegian", "https://www.norwegian.com/en/travel-info/check-in/"),
        ["OS"] = ("Austrian Airlines", "https://www.austrian.com/pl/pl/online-check-in"),
        ["KL"] = ("KLM", "https://www.klm.com/check-in"),
    };

    /// <summary>Kod linii z numeru lotu: „FR 1063” → „FR”, „W61234” → „W6”.</summary>
    public static string Code(string number)
    {
        var n = new string(number.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
        return n.Length >= 3 ? n[..2] : "";
    }

    public static string Name(Flight f) =>
        f.Airline.Trim().Length > 0 ? f.Airline.Trim() : Known.TryGetValue(Code(f.Number), out var a) ? a.Name : Code(f.Number);

    public static string CheckInUrl(Flight f) =>
        Known.TryGetValue(Code(f.Number), out var a) ? a.Url
        : "https://www.google.com/search?q=" + Uri.EscapeDataString($"odprawa online {Name(f)}".Trim());
}
