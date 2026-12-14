namespace Domain;

/// <summary>Wiadomość uczestnika do organizatora (z panelu), np. „mam nowy paszport”.</summary>
public class ParticipantMessage
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PersonId { get; set; }
    public Person? Person { get; set; }
    public Guid? TripId { get; set; }
    public string Text { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ReadAt { get; set; }
}

/// <summary>Kontakt organizatora pokazywany w panelu uczestnika (jeden wpis).</summary>
public class OrganizerProfile
{
    public const int SingleId = 1;
    public int Id { get; set; } = SingleId;
    public string Name { get; set; } = "";
    public string Phone { get; set; } = "";
    /// <summary>Wspólny link gościa (lista wyjazdów): kod zaszyfrowany (ponowne wysłanie) i skrót SHA-256 (wyszukiwanie).</summary>
    public string GuestToken { get; set; } = "";
    public string? GuestTokenHash { get; set; }

    /// <summary>Numer do linku wa.me: same cyfry, bez „+”; polski numer bez kierunkowego dostaje 48.</summary>
    public static string WhatsAppNumber(string phone)
    {
        var digits = new string(phone.Where(char.IsAsciiDigit).ToArray());
        var international = phone.TrimStart().StartsWith('+') || phone.TrimStart().StartsWith("00");
        if (phone.TrimStart().StartsWith("00")) digits = digits[2..];
        return !international && digits.Length == 9 ? "48" + digits : digits;
    }
}
