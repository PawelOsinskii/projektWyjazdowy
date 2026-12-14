using System.Globalization;

namespace Domain;

public enum CheckInBy { Organizer, Participant }

/// <summary>
/// Odprawa osoby na lot – rekord istnieje = odprawa zrobiona. Karta pokładowa (sam plik trzyma baza osobno) jest opcjonalna
/// i można ją dodać dopiero po odprawie.
/// </summary>
public class FlightCheckIn
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid FlightId { get; set; }
    public DateTimeOffset DoneAt { get; set; }
    public CheckInBy DoneBy { get; set; }
    public string? PassContentType { get; set; }
    public int? PassSize { get; set; }
    public DateTimeOffset? PassUploadedAt { get; set; }
    public CheckInBy? PassUploadedBy { get; set; }
    public bool HasPass => PassSize is not null;
}

public enum CheckInState { NotYet, Open, Departed }

/// <summary>Osoba na liście odpraw lotu: odprawa (null – do zrobienia) i czy karta pokładowa jest dostępna.</summary>
public record CheckInPerson(Participant Participant, FlightCheckIn? CheckIn, bool PassAvailable);

/// <summary>Lista odpraw jednego lotu (checklista organizatora).</summary>
public record FlightCheckInList(Flight Flight, DateTime OpensAt, int OpensBeforeHours, CheckInState State, string StatusText,
    IReadOnlyList<CheckInPerson> People, int Pending);

/// <summary>Przypomnienie organizatora: lot z otwartą (albo wkrótce) odprawą i osobami bez odprawy.</summary>
public record CheckInReminder(FlightCheckInList Flight, string Text, string ShortText);

public static class CheckIns
{
    /// <summary>Przypomnienie pojawia się tyle przed otwarciem odprawy.</summary>
    public static readonly TimeSpan RemindAhead = TimeSpan.FromHours(48);

    /// <summary>Karty pokładowe usuwa się tyle po powrocie z wyjazdu.</summary>
    public static readonly TimeSpan KeepPassesAfterReturn = TimeSpan.FromHours(36);

    /// <summary>Ile godzin przed wylotem otwiera się odprawa online: Ryanair 72 h, Wizz Air 24 h, pozostałe linie 36 h.</summary>
    public static int OpensBeforeHours(Flight f) => Airlines.Code(f.Number) switch
    {
        "FR" or "RK" => 72,          // Ryanair, Ryanair UK
        "W6" or "W4" or "W9" => 24,  // Wizz Air (Węgry, Malta, Wielka Brytania)
        _ => 36,
    };

    public static DateTime OpensAt(Flight f) => ParticipantPanel.Departure(f) - TimeSpan.FromHours(OpensBeforeHours(f));

    public static CheckInState State(Flight f, DateTime now) =>
        now >= ParticipantPanel.Departure(f) ? CheckInState.Departed
        : now >= OpensAt(f) ? CheckInState.Open
        : CheckInState.NotYet;

    public static bool IsOpen(Flight f, DateTime now) => State(f, now) == CheckInState.Open;

    public static FlightCheckIn? Of(Participant p, Flight f) => p.CheckIns.FirstOrDefault(c => c.FlightId == f.Id);

    /// <summary>Oznacza odprawę jako zrobioną (gdy już jest – bez zmian). Osoba musi lecieć tym lotem.</summary>
    public static FlightCheckIn Mark(Participant p, Flight f, CheckInBy by, DateTimeOffset at)
    {
        if (p.Flights.All(x => x.Id != f.Id)) throw new InvalidOperationException("Osoba nie leci tym lotem.");
        if (Of(p, f) is { } existing) return existing;
        var c = new FlightCheckIn { FlightId = f.Id, DoneAt = at, DoneBy = by };
        p.CheckIns.Add(c);
        return c;
    }

    /// <summary>Cofa odprawę (razem z kartą pokładową). Zwraca usuniętą odprawę albo null.</summary>
    public static FlightCheckIn? Undo(Participant p, Flight f)
    {
        if (Of(p, f) is not { } c) return null;
        p.CheckIns.Remove(c);
        return c;
    }

    /// <summary>Usuwa odprawy z lotów, którymi osoba już nie leci (np. odpięta od lotu). Zwraca usunięte.</summary>
    public static IReadOnlyList<FlightCheckIn> Prune(Participant p)
    {
        var removed = p.CheckIns.Where(c => p.Flights.All(f => f.Id != c.FlightId)).ToList();
        foreach (var c in removed) p.CheckIns.Remove(c);
        return removed;
    }

    /// <summary>
    /// Do kiedy trzymamy karty pokładowe: 36 h po powrocie. Powrót = później z: najpóźniejszy przylot (bez godziny – koniec dnia)
    /// i koniec ostatniego dnia wyjazdu. Null – wyjazd bez dat i lotów.
    /// </summary>
    public static DateTime? PassesExpireAt(Trip t)
    {
        var moments = t.Flights.Select(f => (f.ArrivalDate ?? f.DepartureDate).ToDateTime(f.ArrivalTime ?? f.DepartureTime ?? TimeOnly.MaxValue))
            .ToList();
        if (TripPeriod.Of(t, DateOnly.MinValue).End is { } end) moments.Add(end.AddDays(1).ToDateTime(TimeOnly.MinValue));
        return moments.Count == 0 ? null : moments.Max() + KeepPassesAfterReturn;
    }

    /// <summary>Karta pokładowa jest wgrana i jeszcze nie minął termin jej usunięcia.</summary>
    public static bool PassAvailable(Trip t, FlightCheckIn? c, DateTime now) =>
        c is { HasPass: true } && (PassesExpireAt(t) is not { } until || now < until);

    /// <summary>Kartę pokładową można wgrać po odprawie, do terminu usuwania kart (36 h po powrocie).</summary>
    public static bool CanUploadPass(Trip t, FlightCheckIn? c, DateTime now) =>
        c is not null && (PassesExpireAt(t) is not { } until || now < until);

    /// <summary>Checklista odpraw: każdy lot wyjazdu (po kolei) z lecącymi osobami i stanem ich odpraw.</summary>
    public static IReadOnlyList<FlightCheckInList> Checklist(Trip t, DateTime now) =>
        TripPlan.SortedFlights(t).Select(f =>
        {
            var people = TripPlan.Passengers(t, f).Select(p =>
            {
                var c = Of(p, f);
                return new CheckInPerson(p, c, PassAvailable(t, c, now));
            }).ToList();
            var state = State(f, now);
            return new FlightCheckInList(f, OpensAt(f), OpensBeforeHours(f), state, StatusText(f, state, now),
                people, people.Count(x => x.CheckIn is null));
        }).ToList();

    /// <summary>
    /// Przypomnienia organizatora: loty przed wylotem, na których ktoś nie ma odprawy, a odprawa jest otwarta
    /// albo otworzy się w ciągu 48 h. Najpierw otwarte, potem najbliższe.
    /// </summary>
    public static IReadOnlyList<CheckInReminder> Reminders(Trip t, DateTime now) =>
        Checklist(t, now)
            .Where(x => x.Pending > 0 && (x.State == CheckInState.Open || (x.State == CheckInState.NotYet && x.OpensAt - now <= RemindAhead)))
            .OrderBy(x => x.State == CheckInState.Open ? 0 : 1).ThenBy(x => x.OpensAt)
            .Select(x => new CheckInReminder(x, ReminderText(x, now), ShortText(x, now)))
            .ToList();

    static string StatusText(Flight f, CheckInState state, DateTime now) => state switch
    {
        CheckInState.Departed => "Lot już się odbył",
        CheckInState.Open => $"Odprawa otwarta – do wylotu {In(ParticipantPanel.Departure(f) - now)}",
        _ => $"Odprawa od {OpensAt(f).ToString("dd.MM, HH:mm", CultureInfo.InvariantCulture)} – za {In(OpensAt(f) - now)} "
             + $"({Airlines.Name(f)}: {OpensBeforeHours(f)} h przed wylotem)",
    };

    static string ReminderText(FlightCheckInList x, DateTime now) =>
        (x.State == CheckInState.Open
            ? $"Odprawa otwarta: {x.Flight.Number} ({TripPlan.Route(x.Flight)}), wylot za {In(ParticipantPanel.Departure(x.Flight) - now)}"
            : $"Odprawa na {x.Flight.Number} ({TripPlan.Route(x.Flight)}) otwiera się za {In(x.OpensAt - now)}")
        + $" – bez odprawy: {Persons(x.Pending)}";

    static string ShortText(FlightCheckInList x, DateTime now) =>
        x.State == CheckInState.Open ? $"odprawa otwarta ({Persons(x.Pending)})" : $"odprawa za {In(x.OpensAt - now)}";

    static string Persons(int n) => n == 1 ? "1 osoba" : n % 10 is >= 2 and <= 4 && n % 100 is < 12 or > 14 ? $"{n} osoby" : $"{n} osób";

    /// <summary>Czas do zdarzenia: „45 min”, „5 h”, „2 dni” (od 48 h).</summary>
    public static string In(TimeSpan span)
    {
        if (span.TotalMinutes < 60) return $"{Math.Max(1, (int)Math.Ceiling(span.TotalMinutes))} min";
        if (span.TotalHours < 48) return $"{(int)Math.Floor(span.TotalHours)} h";
        var days = (int)Math.Floor(span.TotalDays);
        return days == 1 ? "1 dzień" : $"{days} dni";
    }
}

/// <summary>Rodzaj pliku karty pokładowej rozpoznany po zawartości (nie po nazwie): PDF, JPG, PNG, WEBP.</summary>
public static class BoardingPassFile
{
    public const int MaxBytes = 5 * 1024 * 1024;

    public static string? ContentType(ReadOnlySpan<byte> b) =>
        b.StartsWith("%PDF-"u8) ? "application/pdf"
        : b.Length >= 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF ? "image/jpeg"
        : b.StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }) ? "image/png"
        : b.Length >= 12 && b[..4].SequenceEqual("RIFF"u8) && b[8..12].SequenceEqual("WEBP"u8) ? "image/webp"
        : null;

    public static string Extension(string contentType) => contentType switch
    {
        "application/pdf" => "pdf", "image/jpeg" => "jpg", "image/png" => "png", "image/webp" => "webp", _ => "bin",
    };

    /// <summary>Nazwa pobieranego pliku, np. „karta-FR1063-Mariusz-Zielinski.pdf” (bez polskich znaków i spacji).</summary>
    public static string FileName(Flight f, Participant p, string contentType)
    {
        static string Slug(string s)
        {
            var map = new Dictionary<char, char> { ['ą'] = 'a', ['ć'] = 'c', ['ę'] = 'e', ['ł'] = 'l', ['ń'] = 'n', ['ó'] = 'o', ['ś'] = 's', ['ź'] = 'z', ['ż'] = 'z' };
            var chars = s.Trim().Select(c => map.TryGetValue(char.ToLowerInvariant(c), out var r) ? (char.IsUpper(c) ? char.ToUpperInvariant(r) : r) : c)
                .Select(c => char.IsAsciiLetterOrDigit(c) ? c : '-').ToArray();
            return string.Join('-', new string(chars).Split('-', StringSplitOptions.RemoveEmptyEntries));
        }
        return $"karta-{Slug(f.Number)}-{Slug(p.FullName)}.{Extension(contentType)}".Replace("--", "-");
    }
}
