using System.Globalization;
using System.Text;

namespace Domain;

/// <summary>
/// Wydarzenie kalendarza. Start/End: czas lokalny; Zone – strefa IANA (null = godzina „pływająca”, w strefie telefonu).
/// AllDay – wydarzenie całodniowe (Start.Date … End.Date włącznie).
/// </summary>
public record CalendarEvent(string Uid, string Title, string Description, string Location, DateTime Start, DateTime End,
    string? Zone = null, bool AllDay = false, int? AlarmMinutesBefore = null, string? Url = null);

/// <summary>
/// Kalendarz wyjazdu (.ics – iPhone, Android/Google, Outlook): loty, noclegi, punkty planu z godziną; organizator dodatkowo
/// terminy płatności kosztów, uczestnik – otwarcie swojej odprawy. Uczestnik nigdy nie dostaje kwot ani cudzych rezerwacji.
/// </summary>
public static class TripCalendar
{
    static readonly CultureInfo Pl = new("pl-PL");
    static readonly TimeSpan PlanDefault = TimeSpan.FromHours(1);

    /// <summary>Strefa planu: lotnisko docelowe pierwszego lotu ze znaną strefą (null – godzina „pływająca”).</summary>
    public static string? TripZone(Trip t) =>
        TripPlan.SortedFlights(t).Select(f => AirportZones.Of(f.ToCode)).FirstOrDefault(z => z is not null && z != "Europe/Warsaw")
        ?? TripPlan.SortedFlights(t).Select(f => AirportZones.Of(f.ToCode)).FirstOrDefault(z => z is not null);

    public static IReadOnlyList<CalendarEvent> ForOrganizer(Trip t, DateOnly today)
    {
        var list = new List<CalendarEvent>();
        foreach (var f in TripPlan.SortedFlights(t))
        {
            var flying = t.Participants.Where(p => p.Flights.Any(x => x.Id == f.Id)).Select(p => p.FullName).OrderBy(n => n, StringComparer.Create(Pl, true)).ToList();
            var info = Airport.For(f, t.Flights);
            var desc = new List<string>();
            if (info.Text.Length > 0) desc.Add(info.Text);
            if (flying.Count > 0) desc.Add($"Lecą ({flying.Count}): {string.Join(", ", flying)}");
            if (Flight(f, t.Name, desc, alarm: true) is { } e) list.Add(e);
        }
        list.AddRange(Hotels(t));
        list.AddRange(Plan(t));
        foreach (var i in CostSchedule.ToPay(t, today).Items.Where(i => i.Cost.DueDate is not null))
        {
            var c = i.Cost;
            var amount = c.Currency == Currencies.Pln ? Money(i.Balance.Remaining, "zł") : $"{Money(i.Balance.Remaining, c.Currency)} (≈ {Money(i.Balance.RemainingPln, "zł")})";
            var what = c.AutoPay ? "💳 Karta pobierze" : "💳 Zapłać";
            var day = c.DueDate!.Value.ToDateTime(TimeOnly.MinValue);
            list.Add(new($"cost-{c.Id}@wyjazdy", $"{what}: {Name(c)} – {amount}", $"{t.Name}\n{CostSchedule.StateText(i)}", "",
                day, day, AllDay: true, AlarmMinutesBefore: c.AutoPay ? null : 24 * 60));
        }
        return list;
    }

    /// <summary>Kalendarz uczestnika: jego loty (z „bądź na lotnisku” i swoją rezerwacją), otwarcie odprawy, noclegi, plan.</summary>
    public static IReadOnlyList<CalendarEvent> ForParticipant(PanelTrip x)
    {
        var t = x.Trip;
        var list = new List<CalendarEvent>();
        foreach (var pf in x.Flights)
        {
            var desc = new List<string>();
            if (pf.Airport.Text.Length > 0) desc.Add(pf.Airport.Text);
            if (pf.BookingCodes.Count > 0) desc.Add("Rezerwacja: " + string.Join(", ", pf.BookingCodes));
            if (Flight(pf.Flight, t.Name, desc, alarm: true, uidSuffix: x.Me.Id.ToString("N")) is { } e) list.Add(e);
            if (pf.Flight.DepartureTime is not null && pf.CheckInUrl is { } url)
            {
                var opens = CheckIns.OpensAt(pf.Flight);
                list.Add(new($"checkin-{pf.Flight.Id}-{x.Me.Id:N}@wyjazdy", $"🛂 Odprawa online otwarta: {pf.Flight.Number}",
                    $"{t.Name}\nOdprawa {pf.AirlineName} otwiera się {CheckIns.OpensBeforeHours(pf.Flight)} h przed wylotem.\n{url}", "",
                    opens, opens.AddMinutes(15), AirportZones.Poland, AlarmMinutesBefore: 0, Url: url));
            }
        }
        list.AddRange(Hotels(t));
        list.AddRange(Plan(t));
        return list;
    }

    static CalendarEvent? Flight(Flight f, string trip, List<string> desc, bool alarm, string? uidSuffix = null)
    {
        if (f.DepartureTime is not { } dep) return null;
        var start = f.DepartureDate.ToDateTime(dep);
        var fromZone = AirportZones.Of(f.FromCode);
        var end = start.AddHours(2);
        // Przylot w strefie lotniska docelowego – przeliczony na strefę wylotu (kalendarz ma jedną strefę na wydarzenie).
        if (f.ArrivalTime is { } arr)
        {
            var arrival = (f.ArrivalDate ?? f.DepartureDate).ToDateTime(arr);
            var toZone = AirportZones.Of(f.ToCode);
            if (AirportZones.ToUtc(arrival, toZone) is { } arrUtc && AirportZones.ToUtc(start, fromZone) is { } depUtc) end = start + (arrUtc - depUtc);
            else if (arrival > start) end = arrival;
        }
        if (end <= start) end = start.AddHours(2);
        desc.Insert(0, trip);
        return new($"flight-{f.Id}{(uidSuffix is null ? "" : "-" + uidSuffix)}@wyjazdy",
            $"✈️ {f.Number} {TripPlan.Route(f)}", string.Join("\n", desc), Place(f.FromCity, f.FromCode, "lotnisko"),
            start, end, fromZone, AlarmMinutesBefore: alarm ? 180 : null, Url: TripPlan.FlightLink(f));
    }

    static IEnumerable<CalendarEvent> Hotels(Trip t) =>
        TripPlan.SortedHotels(t).Where(h => h.CheckIn is not null).Select(h =>
        {
            var from = h.CheckIn!.Value.ToDateTime(TimeOnly.MinValue);
            var to = (h.CheckOut ?? h.CheckIn!.Value).ToDateTime(TimeOnly.MinValue);
            return new CalendarEvent($"hotel-{h.Id}@wyjazdy", $"🏨 {h.Name}", $"{t.Name}\n{TripPlan.MapsLink(h)}", TripPlan.FullAddress(h),
                from, to, AllDay: true);
        });

    static IEnumerable<CalendarEvent> Plan(Trip t)
    {
        var zone = TripZone(t);
        return t.PlanItems.Where(i => i.Date is not null && i.Time is not null).OrderBy(i => i.Date).ThenBy(i => i.Time).Select(i =>
        {
            var start = i.Date!.Value.ToDateTime(i.Time!.Value);
            var end = start + (i.DurationMinutes is { } m ? TimeSpan.FromMinutes(m) : PlanDefault);
            var location = string.Join(", ", new[] { i.PlaceName, i.Address }.Where(s => !string.IsNullOrWhiteSpace(s)).Distinct());
            var desc = string.Join("\n", new[] { t.Name, i.Description, i.Link ?? "" }.Where(s => !string.IsNullOrWhiteSpace(s)));
            return new CalendarEvent($"plan-{i.Id}@wyjazdy", $"📍 {i.Title}", desc, location, start, end, zone, Url: i.Link);
        });
    }

    static string Place(string city, string code, string what) =>
        city.Length > 0 && code.Length > 0 ? $"{city} ({code}), {what}" : city.Length > 0 ? $"{city}, {what}" : code;

    static string Name(Cost c) => string.IsNullOrWhiteSpace(c.Name) ? "koszt" : c.Name.Trim();

    static string Money(decimal v, string currency) => $"{v.ToString("#,##0.00", Pl)} {currency}";

    // --- Format iCalendar (RFC 5545) ---

    /// <summary>Plik .ics: czasy ze znaną strefą w UTC (Z), bez strefy – „pływające”; linie do 75 bajtów, CRLF.</summary>
    public static string Ics(string name, IEnumerable<CalendarEvent> events, DateTime nowUtc)
    {
        var sb = new StringBuilder();
        void Line(string s) => Fold(sb, s);
        Line("BEGIN:VCALENDAR");
        Line("VERSION:2.0");
        Line("PRODID:-//Wyjazdy//PL");
        Line("CALSCALE:GREGORIAN");
        Line("METHOD:PUBLISH");
        Line("X-WR-CALNAME:" + Escape(name));
        Line("X-PUBLISHED-TTL:PT6H");
        var stamp = nowUtc.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
        foreach (var e in events)
        {
            Line("BEGIN:VEVENT");
            Line("UID:" + e.Uid);
            Line("DTSTAMP:" + stamp);
            if (e.AllDay)
            {
                Line("DTSTART;VALUE=DATE:" + e.Start.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
                Line("DTEND;VALUE=DATE:" + e.End.Date.AddDays(1).ToString("yyyyMMdd", CultureInfo.InvariantCulture));
                Line("TRANSP:TRANSPARENT");
            }
            else
            {
                Line("DTSTART:" + Time(e.Start, e.Zone));
                Line("DTEND:" + Time(e.End, e.Zone));
            }
            Line("SUMMARY:" + Escape(e.Title));
            if (e.Description.Length > 0) Line("DESCRIPTION:" + Escape(e.Description));
            if (e.Location.Length > 0) Line("LOCATION:" + Escape(e.Location));
            if (e.Url is not null) Line("URL:" + e.Url);
            if (e.AlarmMinutesBefore is { } m)
            {
                Line("BEGIN:VALARM");
                Line("ACTION:DISPLAY");
                Line("DESCRIPTION:" + Escape(e.Title));
                Line(m == 0 ? "TRIGGER:PT0S" : $"TRIGGER:-PT{m}M");
                Line("END:VALARM");
            }
            Line("END:VEVENT");
        }
        Line("END:VCALENDAR");
        return sb.ToString();
    }

    static string Time(DateTime local, string? zone) =>
        AirportZones.ToUtc(local, zone) is { } utc
            ? utc.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture)
            : local.ToString("yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture);

    static string Escape(string s) =>
        s.Replace("\\", "\\\\").Replace(";", "\\;").Replace(",", "\\,").Replace("\r\n", "\\n").Replace("\n", "\\n").Replace("\r", "");

    /// <summary>Zawijanie linii co 75 bajtów UTF-8 (kontynuacja zaczyna się od spacji), bez dzielenia znaków.</summary>
    static void Fold(StringBuilder sb, string line)
    {
        var bytes = 0;
        var limit = 75;
        foreach (var rune in line.EnumerateRunes())
        {
            var n = rune.Utf8SequenceLength;
            if (bytes + n > limit) { sb.Append("\r\n "); bytes = 1; limit = 75; }
            sb.Append(rune.ToString());
            bytes += n;
        }
        sb.Append("\r\n");
    }
}
