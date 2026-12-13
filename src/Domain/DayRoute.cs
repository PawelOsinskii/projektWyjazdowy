using System.Globalization;

namespace Domain;

/// <summary>Przystanek trasy dnia: współrzędne (dokładnie) albo tekst (nazwa i adres – Mapy Google same wyszukają).</summary>
public record RouteStop(string Label, double? Latitude, double? Longitude, string? Query)
{
    public string Param => Latitude is { } la && Longitude is { } lo
        ? la.ToString("0.######", CultureInfo.InvariantCulture) + "," + lo.ToString("0.######", CultureInfo.InvariantCulture)
        : Query!;
}

/// <summary>Trasa dnia: od hotelu, w którym się spało, przez punkty planu (po kolei), do hotelu na kolejną noc.</summary>
public record DayRouteInfo(DateOnly Date, IReadOnlyList<RouteStop> Stops, string? Link, int Skipped);

public static class DayRoute
{
    /// <summary>Mapy Google przyjmują w linku najwyżej 9 przystanków pośrednich.</summary>
    public const int MaxWaypoints = 9;

    /// <summary>Hotel, w którym się spało przed tym dniem (zameldowanie &lt; dzień ≤ wymeldowanie).</summary>
    public static Hotel? SleptIn(Trip t, DateOnly day) =>
        TripPlan.SortedHotels(t).FirstOrDefault(h => h.CheckIn < day && day <= h.CheckOut);

    /// <summary>Hotel na noc po tym dniu (zameldowanie ≤ dzień &lt; wymeldowanie).</summary>
    public static Hotel? SleepsIn(Trip t, DateOnly day) =>
        TripPlan.SortedHotels(t).FirstOrDefault(h => h.CheckIn <= day && day < h.CheckOut);

    static RouteStop? Stop(Hotel h) =>
        h.Latitude is not null ? new(h.Name, h.Latitude, h.Longitude, null)
        : Text(h.Name, TripPlan.FullAddress(h)) is { } q ? new(h.Name, null, null, q) : null;

    static RouteStop? Stop(PlanItem i) =>
        i.Latitude is not null ? new(i.Title, i.Latitude, i.Longitude, null)
        : Text(i.PlaceName, i.Address) is { } q ? new(i.Title, null, null, q) : null;

    static string? Text(string name, string address)
    {
        var parts = new[] { name.Trim(), address.Trim() }.Where(x => x.Length > 0).Distinct().ToList();
        return parts.Count == 0 ? null : string.Join(", ", parts);
    }

    static bool Same(RouteStop a, RouteStop b) =>
        a.Latitude is { } la && a.Longitude is { } lo && b.Latitude is { } lb && b.Longitude is { } lob
            ? Nearby.DistanceKm(la, lo, lb, lob) < 0.05
            : a.Param == b.Param;

    /// <summary>
    /// Przystanki: hotel z poprzedniej nocy, punkty dnia z miejscem (w kolejności planu), hotel na następną noc;
    /// kolejne takie same miejsca (np. „Zameldowanie w hotelu” i sam hotel) tylko raz.
    /// Link do nawigacji: bez hotelu na start Mapy Google zaczną od bieżącej lokalizacji.
    /// </summary>
    public static DayRouteInfo For(Trip t, DateOnly day)
    {
        var stops = new List<RouteStop>();
        void Add(RouteStop? s) { if (s is not null && (stops.Count == 0 || !Same(stops[^1], s))) stops.Add(s); }

        var start = SleptIn(t, day) is { } a ? Stop(a) : null;
        Add(start);
        foreach (var i in Itinerary.ItemsOn(t, day)) Add(Stop(i));
        if (SleepsIn(t, day) is { } b) Add(Stop(b));

        // Sam hotel (bez żadnego miejsca w planie) to jeszcze nie trasa.
        var real = stops.Count - (start is null ? 0 : 1);
        if (stops.Count < 2 || real < 1) return new(day, stops, null, 0);

        var origin = start is null ? null : stops[0];
        var rest = start is null ? stops : stops.Skip(1).ToList();
        var destination = rest[^1];
        var waypoints = rest.Take(rest.Count - 1).ToList();
        var skipped = Math.Max(0, waypoints.Count - MaxWaypoints);
        var url = "https://www.google.com/maps/dir/?api=1" +
                  (origin is null ? "" : "&origin=" + Uri.EscapeDataString(origin.Param)) +
                  "&destination=" + Uri.EscapeDataString(destination.Param) +
                  (waypoints.Count == 0 ? "" : "&waypoints=" + string.Join("%7C", waypoints.Take(MaxWaypoints).Select(w => Uri.EscapeDataString(w.Param)))) +
                  "&travelmode=driving";
        return new(day, stops, url, skipped);
    }
}
