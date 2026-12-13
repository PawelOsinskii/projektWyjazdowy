namespace Domain;

public enum TripStatus { Upcoming, Ongoing, Past, NoDates }

/// <summary>Kiedy jest wyjazd: daty (ustawione albo z lotów i hoteli) i stan względem dzisiejszego dnia.</summary>
public record TripPeriod(DateOnly? Start, DateOnly? End, TripStatus Status)
{
    public static TripPeriod Of(Trip t, DateOnly today)
    {
        var (suggestedStart, suggestedEnd) = Itinerary.SuggestedDates(t);
        var start = t.StartDate ?? suggestedStart ?? t.EndDate;
        var end = t.EndDate ?? suggestedEnd ?? start;
        var status = (start, end) switch
        {
            (null, _) or (_, null) => TripStatus.NoDates,
            (_, { } e) when e < today => TripStatus.Past,     // dzień powrotu minął
            ({ } s, _) when s <= today => TripStatus.Ongoing,
            _ => TripStatus.Upcoming,
        };
        return new(start, end, status);
    }

    /// <summary>
    /// Kolejność listy: trwające, nadchodzące od najbliższego, bez dat, a na końcu przeszłe od najświeższego.
    /// </summary>
    public static IEnumerable<T> Sort<T>(IEnumerable<T> trips, Func<T, TripPeriod> period, Func<T, string> name)
    {
        var polish = StringComparer.Create(new("pl-PL"), true);
        return trips
            .OrderBy(x => period(x).Status switch { TripStatus.Ongoing => 0, TripStatus.Upcoming => 1, TripStatus.NoDates => 2, _ => 3 })
            .ThenBy(x => period(x).Status == TripStatus.Past ? DateOnly.MaxValue.DayNumber - period(x).End!.Value.DayNumber : period(x).Start?.DayNumber ?? 0)
            .ThenBy(name, polish);
    }
}
