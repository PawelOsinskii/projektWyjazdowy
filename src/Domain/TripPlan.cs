using System.Globalization;
using System.Text;

namespace Domain;

public enum MessageScope { All, Day, Travel }

/// <summary>Co wysłać: cały wyjazd, jeden dzień (Day) albo loty i noclegi; MapLinks – link do mapy przy każdym punkcie.</summary>
public record MessageOptions(MessageScope Scope, DateOnly? Day = null, bool MapLinks = false);

/// <summary>Plan wyjazdu: kolejność lotów i hoteli, linki oraz tekst do wysłania na WhatsAppa.</summary>
public static class TripPlan
{
    static readonly CultureInfo Pl = new("pl-PL");
    static readonly StringComparer Polish = StringComparer.Create(Pl, ignoreCase: true);
    static readonly string[] Days = ["nd", "pn", "wt", "śr", "cz", "pt", "sb"];

    public static IEnumerable<Flight> SortedFlights(Trip t) =>
        t.Flights.OrderBy(f => f.DepartureDate).ThenBy(f => f.DepartureTime ?? TimeOnly.MinValue).ThenBy(f => f.Number, Polish);

    public static IEnumerable<Hotel> SortedHotels(Trip t) =>
        t.Hotels.OrderBy(h => h.CheckIn ?? DateOnly.MaxValue).ThenBy(h => h.Name, Polish);

    /// <summary>Uczestnicy lecący danym lotem, alfabetycznie.</summary>
    public static IEnumerable<Participant> Passengers(Trip t, Flight f) =>
        t.Participants.Where(p => p.Flights.Any(x => x.Id == f.Id)).OrderBy(p => p.FullName, Polish);

    /// <summary>Uczestnicy bez żadnego lotu (tylko gdy wyjazd ma loty).</summary>
    public static IEnumerable<Participant> WithoutFlight(Trip t) =>
        t.Flights.Count == 0 ? [] : t.Participants.Where(p => p.Flights.Count == 0).OrderBy(p => p.FullName, Polish);

    /// <summary>Strona lotu na Flightradar24 (działa dla samego numeru).</summary>
    public static string FlightLink(Flight f) =>
        "https://www.flightradar24.com/data/flights/" + Uri.EscapeDataString(f.Number.Replace(" ", "").ToLowerInvariant());

    /// <summary>Link do Map Google: wklejony, potem pinezka ze współrzędnych, a na końcu wyszukiwanie po nazwie i adresie.</summary>
    public static string MapsLink(Hotel h)
    {
        const string search = "https://www.google.com/maps/search/?api=1&query=";
        if (!string.IsNullOrWhiteSpace(h.MapsUrl)) return h.MapsUrl;
        if (h is { Latitude: { } lat, Longitude: { } lon })
            return search + lat.ToString("0.######", CultureInfo.InvariantCulture) + "%2C" + lon.ToString("0.######", CultureInfo.InvariantCulture);
        var query = string.Join(", ", new[] { h.Name.Trim(), FullAddress(h) }.Where(x => x.Length > 0));
        return search + Uri.EscapeDataString(query);
    }

    public static string ShortDate(DateOnly d) => $"{d:dd.MM} ({Days[(int)d.DayOfWeek]})";

    /// <summary>„14.02 (pt) 09:40–11:25” (+1 przy przylocie następnego dnia).</summary>
    public static string FlightTime(Flight f)
    {
        var s = ShortDate(f.DepartureDate);
        if (f.DepartureTime is { } dep) s += $" {dep:HH\\:mm}";
        if (f.ArrivalTime is { } arr)
        {
            s += (f.DepartureTime is null ? " przylot " : "–") + $"{arr:HH\\:mm}";
            var days = f.ArrivalDate is { } ad ? ad.DayNumber - f.DepartureDate.DayNumber : 0;
            if (days > 0) s += $" (+{days})";
        }
        return s;
    }

    public static string Route(Flight f) => $"{Place(f.FromCity, f.FromCode)} → {Place(f.ToCity, f.ToCode)}";

    static string Place(string city, string code) =>
        city.Length > 0 && code.Length > 0 ? $"{city} ({code})" : city.Length > 0 ? city : code;

    /// <summary>Adres z miastem; miasta nie powtarza, gdy adres (np. skopiowany z Bookinga) już je zawiera.</summary>
    public static string FullAddress(Hotel h)
    {
        var address = h.Address.Trim();
        var city = h.City.Trim();
        if (city.Length == 0 || address.Contains(city, StringComparison.OrdinalIgnoreCase)) return address;
        return address.Length == 0 ? city : $"{address}, {city}";
    }

    static string Money(decimal v) => v.ToString(v == decimal.Truncate(v) ? "#,0" : "#,0.00", Pl) + " zł";

    /// <summary>
    /// Wiadomość na WhatsAppa: loty z lecącymi, noclegi i cena od osoby.
    /// Nigdy nie zawiera kosztów, zysku, wpłat ani kwot uczestników.
    /// </summary>
    /// <summary>„sb 20.02” – dzień tygodnia i data (do planu dni).</summary>
    public static string DayName(DateOnly d) => $"{Days[(int)d.DayOfWeek]} {d:dd.MM}";

    /// <summary>Loty i noclegi (dotychczasowa wiadomość) – zgodność wstecz.</summary>
    public static string Message(Trip t) => Message(t, new MessageOptions(MessageScope.Travel));

    /// <summary>
    /// Tekst na WhatsAppa: cały wyjazd (loty, noclegi, plan dni, pomysły), jeden dzień (jego loty i punkty)
    /// albo same loty i noclegi. Nigdy kosztów, zysku, wpłat ani kwot uczestników (tylko cena od osoby w wyjeździe organizowanym).
    /// </summary>
    public static string Message(Trip t, MessageOptions o)
    {
        var sb = new StringBuilder();
        var dayOnly = o.Scope == MessageScope.Day && o.Day is not null;
        sb.Append('*').Append(t.Name);
        if (dayOnly) sb.Append(" – ").Append(DayName(o.Day!.Value));
        sb.AppendLine("*");

        var flights = SortedFlights(t).Where(f => !dayOnly || f.DepartureDate == o.Day).ToList();
        if (flights.Count > 0)
        {
            sb.AppendLine().AppendLine("✈️ *Loty*");
            foreach (var f in flights)
            {
                var parts = new[] { FlightTime(f), f.Number, Route(f) };
                sb.AppendLine(string.Join(" · ", parts.Where(x => x.Length > 0)));
                foreach (var (info, who) in Airport.ForPassengers(t, f))
                {
                    sb.Append("   ").Append(info.IsConnection ? "🔁 " : "⏰ ").Append(info.Text);
                    if (who.Count > 0) sb.Append(" (").Append(string.Join(", ", who)).Append(')');
                    sb.AppendLine();
                }
                var names = Passengers(t, f).Select(p => p.FullName).ToList();
                if (names.Count > 0) sb.Append("   Lecą: ").AppendLine(string.Join(", ", names));
            }
            var without = WithoutFlight(t).Select(p => p.FullName).ToList();
            if (!dayOnly && without.Count > 0) sb.Append("Bez przypisanego lotu: ").AppendLine(string.Join(", ", without));
        }

        var hotels = dayOnly ? [] : SortedHotels(t).ToList();
        if (hotels.Count > 0)
        {
            sb.AppendLine().AppendLine("🏨 *Noclegi*");
            foreach (var h in hotels)
            {
                var dates = (h.CheckIn, h.CheckOut) switch
                {
                    ({ } a, { } b) => $" ({a:dd.MM}–{b:dd.MM})",
                    ({ } a, null) => $" (od {a:dd.MM})",
                    (null, { } b) => $" (do {b:dd.MM})",
                    _ => "",
                };
                sb.Append(h.Name).AppendLine(dates);
                var address = FullAddress(h);
                if (address.Length > 0) sb.AppendLine(address);
                sb.AppendLine(MapsLink(h));
                // Pokoje z osobami (bez cen).
                foreach (var r in Hotels.SortedRooms(h))
                {
                    var people = r.Participants.Select(x => x.FullName).Order(StringComparer.Create(new System.Globalization.CultureInfo("pl-PL"), true));
                    var desc = r.Description.Length > 0 ? $", {r.Description}" : "";
                    sb.AppendLine($"   🛏 {r.Name} ({r.Beds}-os.{desc}): {(r.Participants.Count > 0 ? string.Join(", ", people) : "—")}");
                }
            }
        }

        if (!dayOnly && !t.Insurance.IsEmpty)
        {
            sb.AppendLine().AppendLine("🛡️ *Ubezpieczenie*");
            if (t.Insurance.Company.Length > 0) sb.AppendLine(t.Insurance.Company);
            if (t.Insurance.Policy.Length > 0) sb.Append("Polisa: ").AppendLine(t.Insurance.Policy);
            if (t.Insurance.Phone.Length > 0) sb.Append("Telefon alarmowy: ").AppendLine(t.Insurance.Phone);
        }

        if (o.Scope != MessageScope.Travel)
        {
            var days = Itinerary.Days(t).Select((d, n) => (d, n)).Where(x => !dayOnly || x.d == o.Day).ToList();
            var withItems = days.Where(x => Itinerary.ItemsOn(t, x.d).Count > 0).ToList();
            if (withItems.Count > 0)
            {
                if (!dayOnly) sb.AppendLine().AppendLine("📅 *Plan dni*");
                foreach (var (d, n) in withItems)
                {
                    sb.AppendLine();
                    if (!dayOnly) sb.Append("*Dzień ").Append(n + 1).Append(" · ").Append(DayName(d)).AppendLine("*");
                    foreach (var i in Itinerary.ItemsOn(t, d)) Item(sb, i, o.MapLinks);
                    if (DayRoute.For(t, d).Link is { } route) sb.Append("🧭 Trasa: ").AppendLine(route);
                }
            }
            else if (dayOnly) sb.AppendLine().AppendLine("Brak punktów w planie tego dnia.");

            var ideas = Itinerary.ItemsOn(t, null);
            if (!dayOnly && ideas.Count > 0)
            {
                sb.AppendLine().AppendLine("💡 *Do zaplanowania*");
                foreach (var i in ideas) Item(sb, i, o.MapLinks);
            }
        }

        if (!dayOnly && t.Organized && t.PricePerPerson > 0)
            sb.AppendLine().Append("💰 *Cena od osoby:* ").AppendLine(Money(t.PricePerPerson));

        return sb.ToString().TrimEnd();
    }

    static void Item(StringBuilder sb, PlanItem i, bool mapLinks)
    {
        sb.Append(i.Time is { } time ? time.ToString("HH:mm") + " " : "• ").AppendLine(i.Title);
        if (mapLinks && Itinerary.MapsLink(i) is { } link) sb.Append("   📍 ").AppendLine(link);
    }
}
