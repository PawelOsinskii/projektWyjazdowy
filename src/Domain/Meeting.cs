using System.Globalization;

namespace Domain;

/// <summary>Ogłoszenie organizatora dla uczestników wyjazdu, np. „Kolacja przesunięta na 20:00”.</summary>
public class Announcement
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Text { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>Zbiórka (miejsce, dzień, godzina, opis) i ogłoszenia – dla uczestników w panelu.</summary>
public static class Meetings
{
    public const int MaxAnnouncementLength = 1000;
    static readonly CultureInfo Pl = new("pl-PL");

    public static bool Has(Trip t) => t.MeetingPlace.Trim().Length > 0 || t.MeetingDate is not null || t.MeetingTime is not null;

    /// <summary>„pt. 16.06, 12:30 · Lotnisko Chopina, Terminal A” albo null (brak zbiórki).</summary>
    public static string? Text(Trip t)
    {
        if (!Has(t)) return null;
        var when = string.Join(", ", new[] { t.MeetingDate?.ToString("ddd dd.MM", Pl), t.MeetingTime?.ToString("HH:mm", CultureInfo.InvariantCulture) }
            .Where(x => x is not null));
        return string.Join(" · ", new[] { when, t.MeetingPlace.Trim() }.Where(x => x.Length > 0));
    }

    /// <summary>Link do miejsca zbiórki w Mapach Google (null bez miejsca).</summary>
    public static string? MapsLink(Trip t) =>
        t.MeetingPlace.Trim().Length == 0 ? null
        : "https://www.google.com/maps/search/?api=1&query=" + Uri.EscapeDataString(t.MeetingPlace.Trim());

    /// <summary>Ogłoszenia od najnowszego.</summary>
    public static IReadOnlyList<Announcement> Sorted(Trip t) => t.Announcements.OrderByDescending(a => a.CreatedAt).ToList();

    /// <summary>Tekst na WhatsAppa: nazwa wyjazdu i ogłoszenie.</summary>
    public static string WhatsApp(Trip t, Announcement a) => $"📢 *{t.Name}*\n{a.Text.Trim()}";
}
