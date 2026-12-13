using System.Globalization;

namespace Domain;

/// <summary>Plan dzień po dniu: dni wyjazdu i kolejność punktów w dniu.</summary>
public static class Itinerary
{
    /// <summary>Najdłuższy wyjazd, dla którego wypisujemy dni (zabezpieczenie przed pomyłką w datach).</summary>
    public const int MaxDays = 90;

    /// <summary>Daty z lotów i hoteli – podpowiedź, gdy wyjazd nie ma ustawionych dat.</summary>
    public static (DateOnly? Start, DateOnly? End) SuggestedDates(Trip t)
    {
        var dates = t.Flights.SelectMany(f => new[] { (DateOnly?)f.DepartureDate, f.ArrivalDate })
            .Concat(t.Hotels.SelectMany(h => new[] { h.CheckIn, h.CheckOut }))
            .OfType<DateOnly>().ToList();
        return dates.Count == 0 ? (null, null) : (dates.Min(), dates.Max());
    }

    /// <summary>
    /// Dni wyjazdu: od daty początku do końca (albo z lotów i hoteli, gdy dat nie ustawiono),
    /// plus dni punktów planu spoza tego zakresu – żeby żaden punkt nie zniknął.
    /// </summary>
    public static IReadOnlyList<DateOnly> Days(Trip t)
    {
        var (suggestedStart, suggestedEnd) = SuggestedDates(t);
        var start = t.StartDate ?? suggestedStart ?? t.EndDate;
        var end = t.EndDate ?? suggestedEnd ?? start;
        var days = new SortedSet<DateOnly>(t.PlanItems.Where(i => i.Date is not null).Select(i => i.Date!.Value));
        if (start is { } s && end is { } e && e >= s)
            for (var d = s; d <= e && days.Count < MaxDays * 2; d = d.AddDays(1))
                days.Add(d);
        return days.ToList();
    }

    /// <summary>Punkty dnia (null – „Do zaplanowania”) w kolejności.</summary>
    public static List<PlanItem> ItemsOn(Trip t, DateOnly? date) =>
        t.PlanItems.Where(i => i.Date == date).OrderBy(i => i.Order).ToList();

    /// <summary>
    /// Ustawia punkt na miejscu w jego dniu: z godziną – przed pierwszym punktem z późniejszą godziną
    /// (punkty bez godziny zostają tam, gdzie je ustawiono); bez godziny – na końcu dnia.
    /// Punkt musi być już na liście wyjazdu.
    /// </summary>
    public static void Place(Trip t, PlanItem item)
    {
        var others = ItemsOn(t, item.Date).Where(i => i.Id != item.Id).ToList();
        var index = item.Time is { } time
            ? others.FindIndex(i => i.Time is { } other && other > time) is var i and >= 0 ? i : others.Count
            : others.Count;
        others.Insert(index, item);
        Renumber(others);
    }

    /// <summary>Przesuwa punkt o jedno miejsce w górę (-1) lub w dół (+1) w jego dniu. false – już jest na brzegu.</summary>
    public static bool Move(Trip t, PlanItem item, int delta)
    {
        var day = ItemsOn(t, item.Date);
        var from = day.FindIndex(i => i.Id == item.Id);
        var to = from + Math.Sign(delta);
        if (from < 0 || to < 0 || to >= day.Count) return false;
        (day[from], day[to]) = (day[to], day[from]);
        Renumber(day);
        return true;
    }

    static void Renumber(List<PlanItem> day)
    {
        for (var i = 0; i < day.Count; i++) day[i].Order = i;
    }

    /// <summary>Link do Map: pinezka ze współrzędnych, a bez nich wyszukiwanie po nazwie miejsca i adresie.</summary>
    public static string? MapsLink(PlanItem i)
    {
        const string search = "https://www.google.com/maps/search/?api=1&query=";
        if (i is { Latitude: { } lat, Longitude: { } lon })
            return search + lat.ToString("0.######", CultureInfo.InvariantCulture) + "%2C" + lon.ToString("0.######", CultureInfo.InvariantCulture);
        var query = string.Join(", ", new[] { i.PlaceName, i.Address }.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()));
        return query.Length == 0 ? null : search + Uri.EscapeDataString(query);
    }
}
