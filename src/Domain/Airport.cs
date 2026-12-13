namespace Domain;

/// <summary>Kiedy być na lotnisku przed lotem albo – przy przesiadce – ile trwa przesiadka.</summary>
public record AirportInfo(DateOnly? BeAtDate, TimeOnly? BeAt, string? ConnectionPlace, TimeSpan? Connection)
{
    public bool IsConnection => Connection is not null;

    /// <summary>„Na lotnisku najpóźniej o 06:25”, „Przesiadka: Oslo, 1 h 20 min” albo pusty (brak godziny wylotu).</summary>
    public string Text =>
        Connection is { } c ? $"Przesiadka: {ConnectionPlace}, {Airport.Duration(c)}"
        : BeAt is { } at ? $"Na lotnisku najpóźniej o {at:HH\\:mm}"
        : "";
}

/// <summary>
/// „O której na lotnisku”: najpóźniej 1,5 h przed odlotem. Przesiadka – gdy inny lot przylatuje na lotnisko wylotu
/// (po kodzie lotniska, bez kodów – po mieście) najwyżej 12 h wcześniej; wtedy zamiast godziny – czas przesiadki.
/// </summary>
public static class Airport
{
    public static readonly TimeSpan Before = TimeSpan.FromMinutes(90);
    static readonly TimeSpan MaxConnection = TimeSpan.FromHours(12);

    static DateTime? Departure(Flight f) => f.DepartureTime is { } t ? f.DepartureDate.ToDateTime(t) : null;
    static DateTime? Arrival(Flight f) => f.ArrivalTime is { } t ? (f.ArrivalDate ?? f.DepartureDate).ToDateTime(t) : null;

    static bool Same(string a, string b) => a.Trim().Length > 0 && string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    static bool Connects(Flight a, Flight f) =>
        a.Id != f.Id && (a.ToCode.Length > 0 && f.FromCode.Length > 0 ? Same(a.ToCode, f.FromCode) : Same(a.ToCity, f.FromCity));

    /// <param name="flights">Loty, wśród których szukać przesiadki (całego wyjazdu albo jednego uczestnika).</param>
    public static AirportInfo For(Flight f, IEnumerable<Flight> flights)
    {
        if (Departure(f) is not { } dep) return new(null, null, null, null);
        var feeder = flights
            .Where(a => Connects(a, f) && Arrival(a) is { } arr && arr <= dep && dep - arr <= MaxConnection)
            .OrderByDescending(Arrival)
            .FirstOrDefault();
        if (feeder is not null)
            return new(null, null, f.FromCity.Length > 0 ? f.FromCity : f.FromCode, dep - Arrival(feeder)!.Value);
        var at = dep - Before;
        return new(DateOnly.FromDateTime(at), TimeOnly.FromDateTime(at), null, null);
    }

    /// <summary>
    /// Informacja przy locie dla lecących: każdy uczestnik liczony po swoich lotach (np. dolot z Gdańska = przesiadka
    /// w Warszawie, a reszta grupy zaczyna w Warszawie). Bez przypisanych uczestników – po lotach całego wyjazdu.
    /// Najpierw wylatujący stąd, potem przesiadki; Names puste, gdy wszyscy mają to samo.
    /// </summary>
    public static IReadOnlyList<(AirportInfo Info, IReadOnlyList<string> Names)> ForPassengers(Trip t, Flight f)
    {
        var passengers = TripPlan.Passengers(t, f).ToList();
        if (passengers.Count == 0)
        {
            var info = For(f, t.Flights);
            return info.Text.Length == 0 ? [] : [(info, [])];
        }
        var groups = passengers
            .Select(p => (Info: For(f, p.Flights), p.FullName))
            .Where(x => x.Info.Text.Length > 0)
            .GroupBy(x => x.Info)
            .OrderBy(g => g.Key.IsConnection)
            .Select(g => (g.Key, (IReadOnlyList<string>)g.Select(x => x.FullName).ToList()))
            .ToList();
        return groups.Count == 1 ? [(groups[0].Key, [])] : groups;
    }

    /// <summary>„1 h 20 min”, „45 min”, „3 h”.</summary>
    public static string Duration(TimeSpan d)
    {
        var h = (int)d.TotalHours;
        return (h, d.Minutes) switch
        {
            (0, var m) => $"{m} min",
            (var x, 0) => $"{x} h",
            (var x, var m) => $"{x} h {m} min",
        };
    }
}
