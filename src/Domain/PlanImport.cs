using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Domain;

/// <summary>Punkt planu odczytany z odpowiedzi Claude (jeszcze niezapisany). Date = null – „Do zaplanowania”.</summary>
public record ImportedItem(DateOnly? Date, TimeOnly? Time, string Title, PlanItemKind Kind, int? DurationMinutes,
    string PlaceName, string Address, string Description, string? Link);

/// <summary>Wynik odczytu: punkty do dodania i uwagi (co pominięto lub poprawiono).</summary>
public record ImportResult(List<ImportedItem> Items, List<string> Warnings);

/// <summary>
/// Plan od Claude bez płatnego API: prompt z danymi wyjazdu (bez imion, kwot i kosztów) do wklejenia w aplikacji Claude
/// i odczyt odpowiedzi w ustalonym formacie JSON.
/// </summary>
public static class PlanImport
{
    public const int MaxItems = 150;
    /// <summary>Pinezka z wyszukiwarki jest wiarygodna, gdy leży najwyżej tyle od hotelu lub innej pinezki wyjazdu.</summary>
    public const double PinMaxKm = 150;

    static readonly string[] KindNames = ["sightseeing", "food", "activity", "transport", "other"];

    public static string Prompt(Trip t, string? wishes)
    {
        var sb = new StringBuilder();
        var days = Itinerary.Days(t);
        sb.AppendLine("Pomóż mi zaplanować wyjazd dzień po dniu. Poniżej dane wyjazdu.");
        sb.AppendLine();
        sb.Append("Wyjazd: ").AppendLine(t.Name);
        var people = TripCalculator.People(t);
        if (people > 0) sb.Append("Liczba osób: ").Append(people).AppendLine();
        if (days.Count > 0)
            sb.Append("Dni: ").AppendLine(string.Join(", ", days.Select((d, n) => $"dzień {n + 1} = {TripPlan.DayName(d)} ({d:yyyy-MM-dd})")));

        if (t.Flights.Count > 0)
        {
            sb.AppendLine().AppendLine("Loty (godziny lokalne):");
            foreach (var f in TripPlan.SortedFlights(t))
                sb.Append("- ").Append(TripPlan.FlightTime(f)).Append(' ').Append(f.Number).Append(' ').AppendLine(TripPlan.Route(f));
        }
        if (t.Hotels.Count > 0)
        {
            sb.AppendLine().AppendLine("Noclegi:");
            foreach (var h in TripPlan.SortedHotels(t))
            {
                sb.Append("- ").Append(h.Name);
                if (h.CheckIn is { } a) sb.Append($", od {a:yyyy-MM-dd}");
                if (h.CheckOut is { } b) sb.Append($" do {b:yyyy-MM-dd}");
                var address = TripPlan.FullAddress(h);
                if (address.Length > 0) sb.Append(" – ").Append(address);
                sb.AppendLine();
            }
        }

        var planned = t.PlanItems.Where(i => i.Date is not null).OrderBy(i => i.Date).ThenBy(i => i.Order).ToList();
        if (planned.Count > 0)
        {
            sb.AppendLine().AppendLine("Obecny plan:");
            foreach (var g in planned.GroupBy(i => i.Date!.Value))
                sb.Append("- ").Append(TripPlan.DayName(g.Key)).Append(": ")
                  .AppendLine(string.Join("; ", g.Select(i => (i.Time is { } tm ? tm.ToString("HH:mm") + " " : "") + i.Title)));
        }
        var ideas = Itinerary.ItemsOn(t, null);
        if (ideas.Count > 0)
            sb.AppendLine().Append("Pomysły (jeszcze bez dnia): ").AppendLine(string.Join("; ", ideas.Select(i => i.Title)));

        if (!string.IsNullOrWhiteSpace(wishes)) sb.AppendLine().AppendLine("Moje życzenia:").AppendLine(wishes.Trim());

        sb.AppendLine().AppendLine("""
            Ułóż realny plan: uwzględnij godziny lotów, dojazdy między miejscami, przerwy na jedzenie, dni tygodnia
            i godziny otwarcia. Zostaw obecne punkty planu albo zaproponuj ich lepsze ułożenie. Pomysły, na które nie ma czasu,
            wpisz do "ideas".

            Odpowiedz krótkim komentarzem, a potem JEDNYM blokiem JSON dokładnie w tym formacie (bez innych pól):
            ```json
            {
              "days": [
                {
                  "date": "RRRR-MM-DD",
                  "items": [
                    {
                      "time": "09:30",
                      "title": "Krótka nazwa punktu",
                      "kind": "sightseeing",
                      "durationMinutes": 90,
                      "place": "Dokładna nazwa miejsca (do znalezienia na mapie)",
                      "address": "Ulica i numer, miasto",
                      "description": "1–2 zdania: co zobaczyć, bilety, wskazówki",
                      "link": "https://oficjalna-strona"
                    }
                  ]
                }
              ],
              "ideas": [ { "title": "…", "kind": "sightseeing", "place": "…", "address": "…", "description": "…" } ]
            }
            ```
            Zasady: "kind" to jedno z: sightseeing (zwiedzanie), food (jedzenie), activity (aktywność), transport, other.
            "date" tylko z dni wyjazdu. "time" w formacie GG:MM albo null. Pola, których nie znasz, pomiń.
            "place" i "address" podawaj dokładnie, w lokalnym języku – po nich ustawię pinezki na mapie.
            Pisz po polsku (poza nazwami miejsc).
            """);
        return sb.ToString().TrimEnd();
    }

    /// <summary>Odczytuje odpowiedź Claude: wyciąga JSON (także z bloku ```json i z tekstem wokół) i sprawdza punkty.</summary>
    public static ImportResult Parse(Trip t, string? text)
    {
        var items = new List<ImportedItem>();
        var warnings = new List<string>();
        var json = ExtractJson(text ?? "");
        if (json is null)
        {
            warnings.Add("Nie znaleziono planu w formacie JSON. Wklej całą odpowiedź Claude.");
            return new(items, warnings);
        }

        JsonDocument doc;
        try { doc = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip }); }
        catch (JsonException)
        {
            warnings.Add("Plan w odpowiedzi jest uszkodzony (niepoprawny JSON). Poproś Claude o poprawny blok JSON.");
            return new(items, warnings);
        }

        using (doc)
        {
            var root = doc.RootElement;
            var days = Itinerary.Days(t).ToHashSet();
            if (root.ValueKind == JsonValueKind.Object && Prop(root, "days") is { ValueKind: JsonValueKind.Array } dayList)
            {
                foreach (var day in dayList.EnumerateArray())
                {
                    if (day.ValueKind != JsonValueKind.Object) continue;
                    var dateText = Str(day, "date");
                    if (!DateOnly.TryParseExact(dateText, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                    {
                        warnings.Add($"Pominięto dzień z niepoprawną datą „{dateText}”.");
                        continue;
                    }
                    var outside = days.Count > 0 && !days.Contains(date);
                    if (outside) warnings.Add($"{date:dd.MM.yyyy} jest poza datami wyjazdu – punkty z tego dnia trafią do „Do zaplanowania”.");
                    if (Prop(day, "items") is { ValueKind: JsonValueKind.Array } list)
                        foreach (var e in list.EnumerateArray()) Read(e, outside ? null : date, items, warnings);
                }
            }
            var ideas = root.ValueKind == JsonValueKind.Array ? root
                : root.ValueKind == JsonValueKind.Object ? Prop(root, "ideas") : null;
            if (ideas is { ValueKind: JsonValueKind.Array } ideaList)
                foreach (var e in ideaList.EnumerateArray()) Read(e, null, items, warnings);
        }

        if (items.Count > MaxItems)
        {
            warnings.Add($"Za dużo punktów – dodam pierwsze {MaxItems}.");
            items = items.Take(MaxItems).ToList();
        }
        if (items.Count == 0 && warnings.Count == 0) warnings.Add("W planie nie ma żadnych punktów.");
        return new(items, warnings);
    }

    static void Read(JsonElement e, DateOnly? date, List<ImportedItem> items, List<string> warnings)
    {
        if (e.ValueKind != JsonValueKind.Object) return;
        var title = Clip(Str(e, "title"), 200);
        if (title.Length == 0) { warnings.Add("Pominięto punkt bez nazwy."); return; }

        TimeOnly? time = null;
        var timeText = Str(e, "time");
        if (timeText.Length > 0)
        {
            if (TimeOnly.TryParseExact(timeText, ["H:mm", "HH:mm", "HH:mm:ss"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var tm)) time = tm;
            else warnings.Add($"„{title}”: niepoprawna godzina „{timeText}” – punkt bez godziny.");
        }

        var kindText = Str(e, "kind").ToLowerInvariant();
        var kindIndex = Array.IndexOf(KindNames, kindText);
        var kind = kindIndex >= 0 ? (PlanItemKind)kindIndex : PlanItemKind.Other;

        int? duration = Prop(e, "durationMinutes") is { ValueKind: JsonValueKind.Number } d && d.TryGetInt32(out var m) && m is >= 1 and <= 24 * 60 ? m : null;

        var link = Str(e, "link");
        if (link.Length > 0 && (link.Length > 1000 || !Uri.TryCreate(link, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https"))) link = "";

        items.Add(new ImportedItem(date, time, title, kind, duration,
            Clip(Str(e, "place"), 200), Clip(Str(e, "address"), 300), Clip(Str(e, "description"), 4000), link.Length > 0 ? link : null));
    }

    /// <summary>Tekst od pierwszego „{” (albo „[”) do pasującego końca; blok ```json ma pierwszeństwo.</summary>
    internal static string? ExtractJson(string text)
    {
        var fence = text.IndexOf("```json", StringComparison.OrdinalIgnoreCase);
        if (fence >= 0)
        {
            var start = fence + 7;
            var end = text.IndexOf("```", start, StringComparison.Ordinal);
            if (end > start) text = text[start..end];
        }
        var open = text.IndexOfAny(['{', '[']);
        if (open < 0) return null;
        var close = text[open] == '{' ? text.LastIndexOf('}') : text.LastIndexOf(']');
        return close > open ? text[open..(close + 1)] : null;
    }

    internal static JsonElement? Prop(JsonElement e, string name)
    {
        foreach (var p in e.EnumerateObject())
            if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) return p.Value;
        return null;
    }

    internal static string Str(JsonElement e, string name) =>
        Prop(e, name) is { } v ? v.ValueKind switch
        {
            JsonValueKind.String => v.GetString()!.Trim(),
            JsonValueKind.Number => v.GetRawText(),
            _ => "",
        } : "";

    internal static string Clip(string s, int max) => s.Length <= max ? s : s[..max].TrimEnd();

    /// <summary>
    /// Dodaje odczytane punkty do planu (replace – najpierw usuwa cały obecny plan, także pomysły). pins[i] – pinezka
    /// dla items[i] albo null. Punkty z godziną układają się według godziny, bez godziny – w kolejności z odpowiedzi.
    /// Zwraca dodane punkty (tabela w bazie dostaje je przez kolekcję wyjazdu).
    /// </summary>
    public static List<PlanItem> Apply(Trip t, IReadOnlyList<ImportedItem> items, bool replace, IReadOnlyList<(double Lat, double Lon)?>? pins = null)
    {
        if (replace) t.PlanItems.Clear();
        var added = new List<PlanItem>();
        for (var n = 0; n < items.Count; n++)
        {
            var i = items[n];
            var pin = pins is not null && n < pins.Count ? pins[n] : null;
            var item = new PlanItem
            {
                Date = i.Date, Time = i.Time, Title = i.Title, Kind = i.Kind, DurationMinutes = i.DurationMinutes,
                PlaceName = i.PlaceName, Address = i.Address, Description = i.Description, Link = i.Link,
                Latitude = pin?.Lat, Longitude = pin?.Lon,
            };
            t.PlanItems.Add(item);
            Itinerary.Place(t, item);
            added.Add(item);
        }
        return added;
    }

    /// <summary>
    /// Tekst do wyszukania pinezki: miejsce i adres; gdy adresu brak – dopisane miasto hotelu z tego dnia (lub pierwszego hotelu).
    /// null – nie ma czego szukać.
    /// </summary>
    public static string? PinQuery(Trip t, ImportedItem i)
    {
        var place = i.PlaceName.Length > 0 ? i.PlaceName : "";
        if (place.Length == 0 && i.Address.Length == 0) return null;
        if (i.Address.Length > 0) return place.Length > 0 && !i.Address.Contains(place, StringComparison.OrdinalIgnoreCase) ? $"{place}, {i.Address}" : i.Address;
        var city = (Nearby.HotelOn(t, i.Date) ?? TripPlan.SortedHotels(t).FirstOrDefault())?.City.Trim() ?? "";
        return city.Length > 0 && !place.Contains(city, StringComparison.OrdinalIgnoreCase) ? $"{place}, {city}" : place;
    }

    /// <summary>
    /// Czy znaleziona pinezka jest wiarygodna: najwyżej <see cref="PinMaxKm"/> od hotelu lub punktu z pinezką
    /// (wyszukiwarka potrafi zwrócić miejsce o tej samej nazwie w innym kraju). Bez punktów odniesienia – tak.
    /// </summary>
    public static bool PlausiblePin(Trip t, double lat, double lon)
    {
        var refs = t.Hotels.Where(h => h.Latitude is not null && h.Longitude is not null).Select(h => (h.Latitude!.Value, h.Longitude!.Value))
            .Concat(t.PlanItems.Where(i => i.Latitude is not null && i.Longitude is not null).Select(i => (i.Latitude!.Value, i.Longitude!.Value)))
            .ToList();
        return refs.Count == 0 || refs.Any(r => Nearby.DistanceKm(r.Item1, r.Item2, lat, lon) <= PinMaxKm);
    }
}
