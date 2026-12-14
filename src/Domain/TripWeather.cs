using System.Globalization;

namespace Domain;

/// <summary>Miejsce i okres, dla których sprawdzamy pogodę (pobyt w hotelu albo cały wyjazd).</summary>
public record WeatherPlace(string Name, double Latitude, double Longitude, DateOnly From, DateOnly To);

/// <summary>Dzień z Open-Meteo: archiwum (max, min, opad) albo prognoza (też kod pogody i szansa opadu).</summary>
public record DailyWeather(DateOnly Date, double? Max, double? Min, double? Precipitation, int? Code = null, int? RainChance = null);

/// <summary>Typowa pogoda w tym okresie – średnie z lat ubiegłych.</summary>
public record ClimateSummary(int Years, int AvgMax, int AvgMin, int RainyDaysPer10, int HottestMax, int ColdestMin)
{
    public string Text =>
        $"Zwykle w tym okresie: w dzień ok. {AvgMax}°C, w nocy ok. {AvgMin}°C, opady (deszcz lub śnieg) w {RainyDaysPer10} na 10 dni. " +
        $"Najcieplej było {HottestMax}°C, najzimniej {ColdestMin}°C (średnia z {Years} lat).";
}

/// <summary>Prognoza na jeden dzień, gotowa do pokazania.</summary>
public record ForecastDay(DateOnly Date, string Icon, string Text, int? Max, int? Min, int? RainChance);

/// <summary>
/// Pogoda wyjazdu: do 15 dni przed pobytem – prognoza dzienna (Open-Meteo), wcześniej – typowa pogoda z 10 lat
/// w te same dni (archiwum Open-Meteo). Miejsca: hotele z pinezką i datami; bez nich – pierwszy punkt planu z pinezką.
/// </summary>
public static class TripWeather
{
    public const int ForecastDays = 15;
    public const int Years = 10;
    /// <summary>Opad, od którego dzień liczy się jako deszczowy (mm).</summary>
    public const double RainyMm = 1.0;
    static readonly CultureInfo Pl = new("pl-PL");

    public static IReadOnlyList<WeatherPlace> Places(Trip t)
    {
        var hotels = TripPlan.SortedHotels(t)
            .Where(h => h.Latitude is not null && h.Longitude is not null && (h.CheckIn ?? t.StartDate) is not null)
            .Select(h =>
            {
                var from = (h.CheckIn ?? t.StartDate)!.Value;
                var to = h.CheckOut ?? t.EndDate ?? from;
                return new WeatherPlace(Label(h.City, h.Name), h.Latitude!.Value, h.Longitude!.Value, from, to < from ? from : to);
            }).ToList();
        if (hotels.Count > 0) return hotels;
        if (t.StartDate is not { } start) return [];
        var pin = t.PlanItems.Where(i => i.Latitude is not null && i.Longitude is not null).OrderBy(i => i.Date).ThenBy(i => i.Order).FirstOrDefault();
        if (pin is null) return [];
        var end = t.EndDate ?? start;
        return [new WeatherPlace(Label("", pin.PlaceName.Length > 0 ? pin.PlaceName : pin.Title), pin.Latitude!.Value, pin.Longitude!.Value, start, end < start ? start : end)];
    }

    static string Label(string city, string name) => city.Trim().Length > 0 ? city.Trim() : name.Trim();

    /// <summary>Pobyt już minął – pogody nie pokazujemy.</summary>
    public static bool IsPast(WeatherPlace p, DateOnly today) => p.To < today;

    /// <summary>Zakres prognozy (dni pobytu w najbliższych 15 dniach) albo null – wtedy typowa pogoda z archiwum.</summary>
    public static (DateOnly From, DateOnly To)? ForecastRange(WeatherPlace p, DateOnly today)
    {
        var last = today.AddDays(ForecastDays);
        if (IsPast(p, today) || p.From > last) return null;
        return (p.From < today ? today : p.From, p.To > last ? last : p.To);
    }

    /// <summary>Zakres archiwum: te same dni w {Years} poprzednich latach (jedno zapytanie od najstarszego roku).</summary>
    public static (DateOnly From, DateOnly To) ArchiveRange(WeatherPlace p) => (p.From.AddYears(-Years), p.To.AddYears(-1));

    /// <summary>Średnie z dni archiwum, które wypadają w dniach pobytu w kolejnych latach wstecz.</summary>
    public static ClimateSummary? Climate(WeatherPlace p, IEnumerable<DailyWeather> history)
    {
        var rows = new List<(int Year, DailyWeather Day)>();
        foreach (var d in history)
            for (var k = 1; k <= Years; k++)
            {
                var shifted = d.Date.AddYears(k);
                if (shifted >= p.From && shifted <= p.To) { rows.Add((k, d)); break; }
            }
        var max = rows.Where(r => r.Day.Max is not null).Select(r => r.Day.Max!.Value).ToList();
        var min = rows.Where(r => r.Day.Min is not null).Select(r => r.Day.Min!.Value).ToList();
        var rain = rows.Where(r => r.Day.Precipitation is not null).ToList();
        if (max.Count == 0 || min.Count == 0) return null;
        var rainy = rain.Count == 0 ? 0 : (int)Math.Round(10.0 * rain.Count(r => r.Day.Precipitation >= RainyMm) / rain.Count, MidpointRounding.AwayFromZero);
        return new(rows.Select(r => r.Year).Distinct().Count(), R(max.Average()), R(min.Average()), rainy, R(max.Max()), R(min.Min()));
    }

    public static IReadOnlyList<ForecastDay> Forecast(IEnumerable<DailyWeather> days) =>
        days.OrderBy(d => d.Date).Select(d => new ForecastDay(d.Date, Icon(d.Code), Describe(d.Code),
            d.Max is { } x ? R(x) : null, d.Min is { } n ? R(n) : null, d.RainChance)).ToList();

    static int R(double v) => (int)Math.Round(v, MidpointRounding.AwayFromZero);

    /// <summary>Kody pogody WMO (Open-Meteo) → ikona.</summary>
    public static string Icon(int? code) => code switch
    {
        0 => "☀️",
        1 or 2 => "🌤️",
        3 => "☁️",
        45 or 48 => "🌫️",
        >= 51 and <= 57 => "🌦️",
        >= 61 and <= 67 or >= 80 and <= 82 => "🌧️",
        >= 71 and <= 77 or 85 or 86 => "🌨️",
        >= 95 => "⛈️",
        _ => "🌡️",
    };

    public static string Describe(int? code) => code switch
    {
        0 => "słonecznie",
        1 => "przeważnie słonecznie",
        2 => "częściowe zachmurzenie",
        3 => "pochmurno",
        45 or 48 => "mgła",
        >= 51 and <= 57 => "mżawka",
        61 or 80 => "lekki deszcz",
        63 or 81 => "deszcz",
        65 or 82 => "ulewa",
        66 or 67 => "marznący deszcz",
        >= 71 and <= 77 or 85 or 86 => "śnieg",
        >= 95 => "burza",
        _ => "",
    };

    public static string Day(DateOnly d) => d.ToString("ddd dd.MM", Pl);
}
