namespace Domain;

/// <summary>Artykuł w Wikipedii: język (pl, en, it…) i tytuł.</summary>
public record WikiArticle(string Lang, string Title)
{
    public string Url => $"https://{Lang}.wikipedia.org/wiki/{Uri.EscapeDataString(Title.Replace(' ', '_'))}";
}

/// <summary>Opis atrakcji z Wikidanych: krótki opis (np. „muzeum we Weronie”) i wybrany artykuł.</summary>
public record WikiInfo(string? Description, WikiArticle? Article);

/// <summary>Wybór opisu atrakcji z Wikipedii (OpenStreetMap podaje Wikidane i/lub artykuł w języku miejsca).</summary>
public static class Wiki
{
    static readonly string[] Preferred = ["pl", "en"];

    /// <summary>
    /// Artykuł do pokazania: najpierw polski, potem angielski (z Wikidanych), na końcu artykuł z OpenStreetMap
    /// („it:Arena di Verona”) – lepiej opis po włosku niż żaden.
    /// </summary>
    public static WikiArticle? Pick(IReadOnlyDictionary<string, string> sitelinks, string? osmTag)
    {
        foreach (var lang in Preferred)
            if (sitelinks.TryGetValue(lang, out var title) && !string.IsNullOrWhiteSpace(title)) return new(lang, title);
        return Parse(osmTag);
    }

    /// <summary>Krótki opis: polski, potem angielski.</summary>
    public static string? Description(IReadOnlyDictionary<string, string> descriptions)
    {
        foreach (var lang in Preferred)
            if (descriptions.TryGetValue(lang, out var d) && !string.IsNullOrWhiteSpace(d)) return d.Trim();
        return null;
    }

    /// <summary>Znacznik OpenStreetMap „język:Tytuł” → artykuł (null, gdy niepoprawny).</summary>
    public static WikiArticle? Parse(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag)) return null;
        var i = tag.IndexOf(':');
        if (i is < 2 or > 12) return null;
        var lang = tag[..i].Trim().ToLowerInvariant();
        var title = tag[(i + 1)..].Trim();
        return lang.All(c => c is >= 'a' and <= 'z' or '-') && title.Length > 0 && !title.StartsWith('/') ? new(lang, title) : null;
    }

    /// <summary>Poprawny identyfikator Wikidanych („Q641556”).</summary>
    public static bool IsWikidataId(string? id) => id is { Length: > 1 and <= 15 } && id[0] == 'Q' && id[1..].All(char.IsAsciiDigit);

    /// <summary>Skrót opisu do planu: do ~maxChars znaków, na granicy zdania, jeśli się da.</summary>
    public static string Shorten(string text, int maxChars = 600)
    {
        text = text.Trim();
        if (text.Length <= maxChars) return text;
        var cut = text.LastIndexOf(". ", maxChars, StringComparison.Ordinal);
        return cut > maxChars / 3 ? text[..(cut + 1)] : text[..maxChars].TrimEnd() + "…";
    }
}
