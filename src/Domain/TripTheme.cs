using System.Globalization;
using System.Text;

namespace Domain;

/// <summary>Motyw ilustracji wyjazdu (lista wyjazdów, nagłówek, panel uczestnika, strona gościa).</summary>
public enum TripTheme { Stadium, Mountains, Beach, City, Islands, Lake }

public static class TripThemes
{
    /// <summary>Początki słów (bez polskich znaków, małe litery) – pierwsze dopasowanie w kolejności motywów wygrywa.</summary>
    static readonly (TripTheme Theme, string[] Words)[] Rules =
    [
        (TripTheme.Stadium, ["mecz", "stadion", "mistrzostw", "euro 20", "mundial", "liga", "puchar", "derby", "kibic", "final", "u21", "turniej", "arena"]),
        (TripTheme.Mountains, ["narty", "narciar", "ski", "gory", "alpy", "dolomit", "tatry", "zakopane", "campiglio", "stok", "wyciag", "szczyt", "trekking"]),
        (TripTheme.Islands, ["wyspy", "wyspa", "owcze", "faroe", "islandi", "klif", "maderze", "madera", "azory", "kanary", "fiord"]),
        (TripTheme.Beach, ["plaza", "morze", "wakacje", "chorwac", "grecj", "hiszpani", "teneryf", "malta", "cypr", "riviera", "costa", "baltyk"]),
        (TripTheme.Lake, ["mazury", "jezior", "jezioro", "garda", "kajak", "las", "biwak", "pod namiot", "agroturyst"]),
    ];

    /// <summary>Motyw ustawiony ręcznie albo dobrany z nazwy wyjazdu i planu; bez dopasowania – miasto.</summary>
    public static TripTheme For(Trip t) => t.Theme ?? Detect(t);

    public static TripTheme Detect(Trip t)
    {
        // Najpierw sama nazwa (najmocniejsza wskazówka), potem plan i hotele.
        var name = Normalize(t.Name);
        foreach (var (theme, words) in Rules)
            if (words.Any(w => name.Contains(" " + w))) return theme;
        var rest = Normalize(string.Join(" ", t.PlanItems.Select(i => i.Title).Concat(t.Hotels.Select(h => h.Name + " " + h.City))));
        foreach (var (theme, words) in Rules)
            if (words.Any(w => rest.Contains(" " + w))) return theme;
        return TripTheme.City;
    }

    /// <summary>Małe litery bez znaków diakrytycznych („Góry” → „gory”, „ł” → „l”), znaki inne niż litery i cyfry → spacje.</summary>
    internal static string Normalize(string s)
    {
        var d = s.ToLowerInvariant().Replace('ł', 'l').Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(d.Length + 2).Append(' ');
        foreach (var c in d)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(char.IsLetterOrDigit(c) ? c : ' ');
        return sb.Append(' ').ToString();
    }
}
