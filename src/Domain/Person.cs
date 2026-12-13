using System.Globalization;

namespace Domain;

/// <summary>
/// Osoba z bazy organizatora (słownik uczestników). Na wyjazd trafia jako uczestnik (<see cref="Participant"/>).
/// PESEL i numery dokumentów są wrażliwe: w bazie szyfrowane, pokazywane tylko na żądanie, nigdy na WhatsAppie,
/// w wydruku, w prompcie dla Claude ani w panelu uczestnika.
/// </summary>
public class Person
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    public DateOnly? BirthDate { get; set; }
    public string Pesel { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Note { get; set; } = "";
    public List<PersonDocument> Documents { get; set; } = [];
    /// <summary>Skrót (SHA-256) kodu z osobistego linku do panelu – po nim szukamy osoby; kopia bazy nie zdradza linków.</summary>
    public string? AccessTokenHash { get; set; }
    /// <summary>Kod linku (w bazie zaszyfrowany) – do ponownego wysłania linku.</summary>
    public string AccessToken { get; set; } = "";

    public string FullName => $"{FirstName} {LastName}".Trim();
}

public enum DocumentKind { IdCard, Passport }

/// <summary>Dokument podróży: rodzaj, numer (wrażliwy), data ważności.</summary>
public class PersonDocument
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DocumentKind Kind { get; set; }
    public string Number { get; set; } = "";
    public DateOnly? ExpiresOn { get; set; }
}

public static class People
{
    static readonly StringComparer Polish = StringComparer.Create(new CultureInfo("pl-PL"), ignoreCase: true);

    public static IEnumerable<Person> Sorted(IEnumerable<Person> people) =>
        people.OrderBy(p => p.LastName, Polish).ThenBy(p => p.FirstName, Polish);

    /// <summary>„Jan Maria Kowalski” → („Jan”, „Maria Kowalski”); jedno słowo – samo imię.</summary>
    public static (string First, string Last) SplitName(string? fullName)
    {
        var parts = (fullName ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.Length == 0 ? ("", "") : (parts[0], string.Join(' ', parts.Skip(1)));
    }

    /// <summary>Klucz porównania nazwisk (ta sama osoba): bez wielkości liter i nadmiarowych spacji.</summary>
    public static string NameKey(string? fullName) =>
        string.Join(' ', (fullName ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToLower(new CultureInfo("pl-PL"));

    public static string DocumentName(DocumentKind k) => k == DocumentKind.Passport ? "Paszport" : "Dowód osobisty";

    /// <summary>
    /// Uwagi do odprawy na wyjazd kończący się w dniu tripEnd: brak dokumentu, dokument nieważny przed powrotem.
    /// Wystarczy jeden ważny dokument (dowód albo paszport) – jeśli jest, nie zgłasza innych.
    /// </summary>
    public static IReadOnlyList<string> CheckInIssues(Person p, DateOnly? tripEnd, DateOnly today)
    {
        if (p.Documents.Count == 0) return ["brak dokumentu"];
        var needed = tripEnd ?? today;
        bool Valid(PersonDocument d) => d.ExpiresOn is not { } e || e >= needed;
        if (p.Documents.Any(Valid)) return [];
        return p.Documents
            .Select(d => d.ExpiresOn < today
                ? $"{DocumentName(d.Kind).ToLowerInvariant()} nieważny od {d.ExpiresOn:dd.MM.yyyy}"
                : $"{DocumentName(d.Kind).ToLowerInvariant()} ważny tylko do {d.ExpiresOn:dd.MM.yyyy}")
            .ToList();
    }
}

/// <summary>PESEL: 11 cyfr, suma kontrolna, data urodzenia zakodowana w numerze.</summary>
public static class Pesel
{
    static readonly int[] Weights = [1, 3, 7, 9, 1, 3, 7, 9, 1, 3];

    public static bool IsValid(string? pesel)
    {
        if (pesel is not { Length: 11 } || !pesel.All(char.IsAsciiDigit)) return false;
        var sum = 0;
        for (var i = 0; i < 10; i++) sum += Weights[i] * (pesel[i] - '0');
        return (10 - sum % 10) % 10 == pesel[10] - '0' && BirthDate(pesel) is not null;
    }

    /// <summary>Data urodzenia z PESEL-u (miesiąc +20 dla 2000–2099, +80 dla 1800–1899 itd.); null – niepoprawna.</summary>
    public static DateOnly? BirthDate(string pesel)
    {
        if (pesel.Length < 6 || !pesel[..6].All(char.IsAsciiDigit)) return null;
        var yy = int.Parse(pesel[..2]);
        var mm = int.Parse(pesel[2..4]);
        var dd = int.Parse(pesel[4..6]);
        var (century, month) = mm switch
        {
            > 80 => (1800, mm - 80),
            > 60 => (2200, mm - 60),
            > 40 => (2100, mm - 40),
            > 20 => (2000, mm - 20),
            _ => (1900, mm),
        };
        if (month is < 1 or > 12 || dd < 1 || dd > DateTime.DaysInMonth(century + yy, month)) return null;
        return new DateOnly(century + yy, month, dd);
    }
}
