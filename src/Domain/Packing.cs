namespace Domain;

/// <summary>„Co zabrać”: lista organizatora (jedna pozycja w linii) i podpowiedzi zależne od motywu wyjazdu.</summary>
public static class Packing
{
    public const int MaxLength = 3000;

    public static IReadOnlyList<string> Items(Trip t) => Guests.Lines(t.PackingText);

    static readonly string[] Always = ["Dowód osobisty lub paszport", "Karta EKUZ / polisa ubezpieczenia", "Telefon, ładowarka i powerbank", "Leki"];
    static readonly string[] Flying = ["Bagaż podręczny w limicie linii", "Płyny do 100 ml w przezroczystej torebce", "Karta pokładowa w telefonie"];
    static readonly string[] Abroad = ["Karta płatnicza bez opłat za walutę lub gotówka", "Przejściówka do gniazdka (jeśli potrzebna)"];

    static readonly Dictionary<TripTheme, string[]> ByTheme = new()
    {
        [TripTheme.Stadium] = ["Szalik i koszulka", "Bilet na mecz (w telefonie)", "Peleryna przeciwdeszczowa (parasoli nie wpuszczają)"],
        [TripTheme.Mountains] = ["Gogle i kask", "Rękawice, czapka, komin", "Bielizna termoaktywna", "Krem z filtrem i pomadka"],
        [TripTheme.Beach] = ["Strój kąpielowy i ręcznik", "Krem z filtrem", "Okulary przeciwsłoneczne", "Klapki"],
        [TripTheme.City] = ["Wygodne buty do chodzenia", "Mały plecak na zwiedzanie"],
        [TripTheme.Islands] = ["Kurtka przeciwdeszczowa i wiatrówka", "Buty trekkingowe", "Ciepła warstwa (polar)"],
        [TripTheme.Lake] = ["Środek na komary", "Kurtka przeciwdeszczowa", "Strój kąpielowy"],
    };

    /// <summary>Podpowiedzi do motywu (lot – zasady bagażu, za granicą – płatności), bez pozycji, które już są na liście.</summary>
    public static IReadOnlyList<string> Suggestions(Trip t)
    {
        var abroad = TripPlan.SortedHotels(t).Any() || t.Flights.Count > 0;
        var all = Always.Concat(t.Flights.Count > 0 ? Flying : []).Concat(abroad ? Abroad : []).Concat(ByTheme[TripThemes.For(t)]);
        var have = Items(t).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return all.Where(x => !have.Contains(x)).ToList();
    }
}
