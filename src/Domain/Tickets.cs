namespace Domain;

/// <summary>
/// Bilet lub voucher wgrany przez organizatora (np. „Bilet: Polska – Serbia”, „Voucher na transfer”): dla jednej osoby
/// albo dla wszystkich uczestników (ParticipantId = null). Plik w osobnej tabeli; usuwany 36 h po powrocie (jak karty pokładowe).
/// </summary>
public class TripTicket
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Title { get; set; } = "";
    /// <summary>Dla kogo; null – dla wszystkich uczestników wyjazdu.</summary>
    public Guid? ParticipantId { get; set; }
    public string ContentType { get; set; } = "";
    public int Size { get; set; }
    public DateTimeOffset UploadedAt { get; set; }
}

public static class Tickets
{
    public const int MaxTitle = 100;

    /// <summary>Do kiedy pliki są dostępne (36 h po powrocie); null – wyjazd bez dat i lotów (bez limitu).</summary>
    public static DateTime? ExpireAt(Trip t) => CheckIns.PassesExpireAt(t);

    public static bool Available(Trip t, DateTime now) => ExpireAt(t) is not { } until || now < until;

    /// <summary>Bilety uczestnika: jego własne i wspólne dla wszystkich (organizator / rodzina też je widzi).</summary>
    public static IReadOnlyList<TripTicket> For(Trip t, Participant me, DateTime now) =>
        !Available(t, now) ? []
        : t.Tickets.Where(x => x.ParticipantId is null || x.ParticipantId == me.Id).OrderBy(x => x.ParticipantId is null).ThenBy(x => x.Title).ToList();

    public static string FileName(TripTicket x)
    {
        var map = new Dictionary<char, char> { ['ą'] = 'a', ['ć'] = 'c', ['ę'] = 'e', ['ł'] = 'l', ['ń'] = 'n', ['ó'] = 'o', ['ś'] = 's', ['ź'] = 'z', ['ż'] = 'z' };
        var chars = x.Title.Trim().ToLowerInvariant().Select(c => map.TryGetValue(c, out var r) ? r : c)
            .Select(c => char.IsAsciiLetterOrDigit(c) ? c : '-').ToArray();
        var slug = string.Join('-', new string(chars).Split('-', StringSplitOptions.RemoveEmptyEntries));
        return $"{(slug.Length == 0 ? "bilet" : slug)}.{BoardingPassFile.Extension(x.ContentType)}";
    }
}
