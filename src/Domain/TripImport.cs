using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Domain;

/// <summary>Odniesienie do lotu albo uczestnika: istniejący w wyjeździe (Id) albo z tego importu (indeks na liście).</summary>
public record ImportRef(Guid? ExistingId, int? Index);

public record ImportPayment(decimal Amount, DateOnly? PaidOn, decimal? AmountPln);

/// <summary>Exists – taki lot (numer i data) już jest w wyjeździe: domyślnie pomijany.</summary>
public record ImportFlight(string Number, string Airline, string FromCode, string FromCity, string ToCode, string ToCity,
    DateOnly DepartureDate, TimeOnly? DepartureTime, DateOnly? ArrivalDate, TimeOnly? ArrivalTime, bool Exists);

/// <summary>
/// Uczestnik: ExistingParticipantId – już na liście wyjazdu (domyślnie pomijany); PersonId – osoba z bazy o tym imieniu
/// i nazwisku (null – powstanie nowa osoba).
/// </summary>
public record ImportParticipant(string FullName, bool Organizer, decimal? AmountDue, string? BookingCode,
    IReadOnlyList<ImportRef> Flights, IReadOnlyList<ImportPayment> Payments, Guid? ExistingParticipantId, Guid? PersonId);

public record ImportRoom(string Name, int Beds, string Description, decimal? Price, IReadOnlyList<ImportRef> People, IReadOnlyList<string> PeopleNames);

/// <summary>Hotel; Exists – hotel o tej nazwie i dacie zameldowania już jest w wyjeździe.</summary>
public record ImportHotel(string Name, string Address, string City, DateOnly? CheckIn, DateOnly? CheckOut, decimal? Price, string Currency,
    IReadOnlyList<ImportRoom> Rooms, bool Exists);

/// <summary>Koszt (rodzaj dopasowany po nazwie, nieznany – „Inne”); Exists – koszt o tej nazwie i kwocie już jest.</summary>
public record ImportCost(Guid CategoryId, string CategoryName, string Name, decimal Amount, string Currency, bool PerPerson,
    DateOnly? DueDate, IReadOnlyList<ImportPayment> Payments, bool Exists);

public record TripImportResult(IReadOnlyList<ImportFlight> Flights, IReadOnlyList<ImportParticipant> Participants,
    IReadOnlyList<ImportHotel> Hotels, IReadOnlyList<ImportCost> Costs, IReadOnlyList<string> Warnings)
{
    public bool IsEmpty => Flights.Count + Participants.Count + Hotels.Count + Costs.Count == 0;
}

/// <summary>
/// Import lotów, uczestników (z wpłatami i rezerwacjami), hoteli z pokojami i kosztów z odpowiedzi Claude (bez płatnego API):
/// prompt z formatem JSON, odczyt i dopasowanie do wyjazdu i bazy osób. Zapis robi aplikacja zwykłymi zmianami (z walidacją API).
/// </summary>
public static class TripImport
{
    const int MaxPerSection = 100;
    static readonly StringComparer Polish = StringComparer.Create(new CultureInfo("pl-PL"), ignoreCase: true);
    static readonly string[] DateFormats = ["yyyy-MM-dd"];
    static readonly string[] TimeFormats = ["H:mm", "HH:mm", "HH:mm:ss"];

    public static string Prompt(Trip t)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Przepisz dane z materiałów, które wkleję niżej (potwierdzenia lotów i hoteli, tabelka z uczestnikami, kwotami i wpłatami),");
        sb.AppendLine("do jednego bloku ```json w dokładnie takim formacie (pomiń sekcje i pola, których nie ma w materiałach – niczego nie zgaduj):");
        sb.AppendLine();
        sb.AppendLine("""
            ```json
            {
              "flights": [
                { "number": "LO573", "airline": "LOT", "fromCode": "WAW", "fromCity": "Warszawa", "toCode": "BEG", "toCity": "Belgrad",
                  "date": "2027-06-16", "departure": "14:55", "arrivalDate": "2027-06-16", "arrival": "16:35" }
              ],
              "participants": [
                { "name": "Imię Nazwisko", "organizer": false, "amountDue": 1300, "bookingCode": "XAXR6E",
                  "flights": ["LO573", "LO572"], "payments": [ { "amount": 900, "date": "2026-12-14" } ] }
              ],
              "hotels": [
                { "name": "Nobel Gallery Hotel", "address": "Višegradska 23", "city": "Belgrad", "checkIn": "2027-06-16", "checkOut": "2027-06-20",
                  "price": null, "currency": "EUR",
                  "rooms": [ { "name": "Dwuosobowy 1", "beds": 2, "description": "1 łóżko podwójne", "price": 754.28, "people": ["Imię Nazwisko"] } ] }
              ],
              "costs": [
                { "category": "Loty", "name": "Loty LO573 / LO572", "amount": 5846.90, "currency": "PLN", "perPerson": false, "dueDate": null,
                  "payments": [ { "amount": 5846.90, "date": "2026-12-14", "amountPln": null } ] }
              ]
            }
            ```
            """);
        sb.AppendLine("Zasady:");
        sb.AppendLine("- Daty RRRR-MM-DD, godziny GG:MM (czas lokalny lotniska). Kwoty jako liczby z kropką, bez „zł”. Waluta: kod ISO (PLN, EUR…).");
        sb.AppendLine("- \"organizer\": true – organizator albo jego rodzina (jadą, nie płacą). \"amountDue\" – indywidualna kwota do zapłaty, tylko gdy jest podana.");
        sb.AppendLine("- \"flights\" przy uczestniku: numery lotów, którymi leci (\"all\" – wszystkie loty). \"payments\" uczestnika – jego wpłaty do organizatora.");
        sb.AppendLine("- Hotel: \"price\" (cena całkowita) albo pokoje z cenami – nie oba. Cena hotelu sama trafia do kosztów, więc nie dodawaj noclegu w \"costs\".");
        sb.AppendLine("- \"category\" kosztu: Loty, Nocleg, Paliwo i opłaty, Transport na miejscu, Bilety, Jedzenie, Ubezpieczenie albo Inne.");
        sb.AppendLine("- \"payments\" kosztu – ile już zapłacono (w walucie kosztu); przy walucie innej niż PLN podaj też \"amountPln\" (ile pobrało z karty).");
        sb.AppendLine("- Imiona i nazwiska pisz pełne, tak samo w uczestnikach i w pokojach.");

        var existing = TripPlan.SortedFlights(t).ToList();
        if (existing.Count > 0 || t.Hotels.Count > 0)
        {
            sb.AppendLine().AppendLine("W wyjeździe już są (nie powtarzaj ich):");
            foreach (var f in existing) sb.Append("- lot ").Append(f.Number).Append(' ').AppendLine(f.DepartureDate.ToString("yyyy-MM-dd"));
            foreach (var h in TripPlan.SortedHotels(t)) sb.Append("- hotel ").AppendLine(h.Name);
        }
        sb.AppendLine().AppendLine($"Wyjazd: {t.Name}" + (t.StartDate is { } s ? $" ({s:yyyy-MM-dd} – {t.EndDate:yyyy-MM-dd})" : ""));
        sb.AppendLine().AppendLine("Materiały:");
        return sb.ToString().TrimEnd() + "\n";
    }

    /// <summary>Odczytuje odpowiedź Claude i dopasowuje ją do wyjazdu (duplikaty), bazy osób i rodzajów kosztów.</summary>
    public static TripImportResult Parse(Trip t, IEnumerable<Person> people, IEnumerable<CostCategory> categories, string? text)
    {
        var warnings = new List<string>();
        var empty = new TripImportResult([], [], [], [], warnings);
        var json = PlanImport.ExtractJson(text ?? "");
        if (json is null) { warnings.Add("Nie znaleziono danych w formacie JSON. Wklej całą odpowiedź Claude."); return empty; }
        JsonDocument doc;
        try { doc = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip }); }
        catch (JsonException) { warnings.Add("Dane w odpowiedzi są uszkodzone (niepoprawny JSON). Poproś Claude o poprawny blok JSON."); return empty; }

        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) { warnings.Add("Odpowiedź powinna być obiektem JSON z sekcjami flights, participants, hotels, costs."); return empty; }

            var flights = Items(root, "flights", warnings, "lotów").Select(e => ReadFlight(e, t, warnings)).OfType<ImportFlight>().ToList();
            var personList = people.ToList();
            var participantsRaw = Items(root, "participants", warnings, "uczestników").ToList();
            var names = participantsRaw.Select(e => Name(PlanImport.Str(e, "name"))).ToList();
            var participants = new List<ImportParticipant>();
            var seen = new HashSet<string>(Polish);
            for (var i = 0; i < participantsRaw.Count; i++)
            {
                if (names[i].Length == 0) { warnings.Add("Pominięto uczestnika bez imienia i nazwiska."); continue; }
                if (!seen.Add(names[i])) { warnings.Add($"„{names[i]}” jest na liście dwa razy – biorę pierwszy wpis."); continue; }
                participants.Add(ReadParticipant(participantsRaw[i], names[i], t, flights, personList, warnings));
            }
            var hotels = Items(root, "hotels", warnings, "hoteli").Select(e => ReadHotel(e, t, participants, warnings)).OfType<ImportHotel>().ToList();
            var cats = categories.ToList();
            var costs = Items(root, "costs", warnings, "kosztów").Select(e => ReadCost(e, t, cats, warnings)).OfType<ImportCost>().ToList();
            var result = new TripImportResult(flights, participants, hotels, costs, warnings);
            if (result.IsEmpty && warnings.Count == 0) warnings.Add("W odpowiedzi nie ma lotów, uczestników, hoteli ani kosztów.");
            return result;
        }
    }

    static IEnumerable<JsonElement> Items(JsonElement root, string name, List<string> warnings, string what)
    {
        if (PlanImport.Prop(root, name) is not { ValueKind: JsonValueKind.Array } list) return [];
        var items = list.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.Object).ToList();
        if (items.Count > MaxPerSection) { warnings.Add($"Za dużo {what} – biorę pierwsze {MaxPerSection}."); items = items.Take(MaxPerSection).ToList(); }
        return items;
    }

    /// <summary>Imię i nazwisko bez nadmiarowych spacji.</summary>
    static string Name(string s) => PlanImport.Clip(string.Join(' ', s.Split(' ', StringSplitOptions.RemoveEmptyEntries)), 200);

    /// <summary>Numer lotu do porównań: bez spacji, wielkie litery („lo 573” = „LO573”).</summary>
    public static string FlightKey(string number) => new string(number.Where(c => !char.IsWhiteSpace(c)).ToArray()).ToUpperInvariant();

    static ImportFlight? ReadFlight(JsonElement e, Trip t, List<string> warnings)
    {
        var number = PlanImport.Clip(PlanImport.Str(e, "number"), 20);
        if (number.Length == 0) { warnings.Add("Pominięto lot bez numeru."); return null; }
        if (Date(e, "date") is not { } date) { warnings.Add($"Lot {number}: brak albo zła data wylotu – pominięty."); return null; }
        var exists = t.Flights.Any(f => FlightKey(f.Number) == FlightKey(number) && f.DepartureDate == date);
        return new ImportFlight(number, PlanImport.Clip(PlanImport.Str(e, "airline"), 100),
            Code(e, "fromCode"), PlanImport.Clip(PlanImport.Str(e, "fromCity"), 100), Code(e, "toCode"), PlanImport.Clip(PlanImport.Str(e, "toCity"), 100),
            date, Time(e, "departure", number, warnings), Date(e, "arrivalDate"), Time(e, "arrival", number, warnings), exists);
    }

    static ImportParticipant ReadParticipant(JsonElement e, string name, Trip t, IReadOnlyList<ImportFlight> flights, List<Person> people, List<string> warnings)
    {
        var organizer = PlanImport.Prop(e, "organizer") is { ValueKind: JsonValueKind.True };
        var due = Amount(e, "amountDue");
        if (organizer) due = null;
        var code = PlanImport.Clip(PlanImport.Str(e, "bookingCode").ToUpperInvariant(), 20);

        var refs = new List<ImportRef>();
        var flightProp = PlanImport.Prop(e, "flights");
        if (flightProp is { ValueKind: JsonValueKind.String } s && s.GetString()!.Trim().Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            refs.AddRange(t.Flights.Select(f => new ImportRef(f.Id, null)));
            refs.AddRange(flights.Select((f, i) => (f, i)).Where(x => !x.f.Exists).Select(x => new ImportRef(null, x.i)));
        }
        else if (flightProp is { ValueKind: JsonValueKind.Array } list)
            foreach (var n in list.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => FlightKey(x.GetString()!)))
            {
                var found = false;
                foreach (var f in t.Flights.Where(f => FlightKey(f.Number) == n)) { refs.Add(new(f.Id, null)); found = true; }
                for (var i = 0; i < flights.Count; i++)
                    if (!flights[i].Exists && FlightKey(flights[i].Number) == n) { refs.Add(new(null, i)); found = true; }
                if (!found) warnings.Add($"{name}: nie ma lotu {n} – pominięty przy tej osobie.");
            }

        var payments = Payments(e, "PLN", name, warnings);
        var existing = t.Participants.FirstOrDefault(p => Polish.Equals(Name(p.FullName), name));
        var person = people.FirstOrDefault(p => Polish.Equals(Name(p.FullName), name));
        return new ImportParticipant(name, organizer, due, code.Length > 0 ? code : null, refs.Distinct().ToList(), payments, existing?.Id, person?.Id);
    }

    static ImportHotel? ReadHotel(JsonElement e, Trip t, IReadOnlyList<ImportParticipant> participants, List<string> warnings)
    {
        var name = PlanImport.Clip(PlanImport.Str(e, "name"), 200);
        if (name.Length == 0) { warnings.Add("Pominięto hotel bez nazwy."); return null; }
        var currency = Currency(e, name, warnings);
        var rooms = new List<ImportRoom>();
        if (PlanImport.Prop(e, "rooms") is { ValueKind: JsonValueKind.Array } list)
            foreach (var r in list.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Object))
            {
                var beds = PlanImport.Prop(r, "beds") is { ValueKind: JsonValueKind.Number } b && b.TryGetInt32(out var n) ? n : 2;
                if (beds is < 1 or > 12) { warnings.Add($"{name}: liczba miejsc w pokoju {beds} – ustawiam 2."); beds = 2; }
                var people = new List<ImportRef>();
                var peopleNames = new List<string>();
                if (PlanImport.Prop(r, "people") is { ValueKind: JsonValueKind.Array } ppl)
                    foreach (var pn in ppl.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => Name(x.GetString()!)))
                    {
                        if (Person(pn, t, participants) is { } reference) { people.Add(reference); peopleNames.Add(pn); }
                        else warnings.Add($"{name}: „{pn}” nie ma na liście uczestników – nie trafi do pokoju.");
                    }
                rooms.Add(new ImportRoom(PlanImport.Clip(PlanImport.Str(r, "name"), 100) is { Length: > 0 } rn ? rn : $"Pokój {rooms.Count + 1}",
                    beds, PlanImport.Clip(PlanImport.Str(r, "description"), 300), Amount(r, "price"), people, peopleNames));
            }
        var price = rooms.Count > 0 ? null : Amount(e, "price");
        var checkIn = Date(e, "checkIn");
        var exists = t.Hotels.Any(h => Polish.Equals(h.Name.Trim(), name) && h.CheckIn == checkIn);
        return new ImportHotel(name, PlanImport.Clip(PlanImport.Str(e, "address"), 300), PlanImport.Clip(PlanImport.Str(e, "city"), 100),
            checkIn, Date(e, "checkOut"), price, currency, rooms, exists);
    }

    static ImportCost? ReadCost(JsonElement e, Trip t, List<CostCategory> categories, List<string> warnings)
    {
        var name = PlanImport.Clip(PlanImport.Str(e, "name"), 200);
        var catName = PlanImport.Str(e, "category");
        var category = categories.FirstOrDefault(c => Polish.Equals(c.Name, catName));
        if (category is null)
        {
            category = categories.FirstOrDefault(c => c.Id == CostCategory.OtherId) ?? CostCategory.Defaults.Last();
            if (catName.Length > 0) warnings.Add($"Koszt „{(name.Length > 0 ? name : catName)}”: nie ma rodzaju „{catName}” – wpisuję „{category.Name}”.");
        }
        if (Amount(e, "amount") is not { } amount) { warnings.Add($"Pominięto koszt „{(name.Length > 0 ? name : category.Name)}” bez kwoty."); return null; }
        var label = name.Length > 0 ? name : category.Name;
        var currency = Currency(e, label, warnings);
        var exists = t.Costs.Any(c => Polish.Equals(c.Name.Trim(), name) && c.Amount == amount && c.Currency == currency);
        return new ImportCost(category.Id, category.Name, name, amount, currency, PlanImport.Prop(e, "perPerson") is { ValueKind: JsonValueKind.True },
            Date(e, "dueDate"), Payments(e, currency, label, warnings), exists);
    }

    static ImportRef? Person(string name, Trip t, IReadOnlyList<ImportParticipant> participants)
    {
        for (var i = 0; i < participants.Count; i++)
            if (Polish.Equals(participants[i].FullName, name))
                return participants[i].ExistingParticipantId is { } id ? new(id, null) : new(null, i);
        return t.Participants.FirstOrDefault(p => Polish.Equals(Name(p.FullName), name)) is { } existing ? new(existing.Id, null) : null;
    }

    static List<ImportPayment> Payments(JsonElement e, string currency, string who, List<string> warnings)
    {
        var list = new List<ImportPayment>();
        if (PlanImport.Prop(e, "payments") is not { ValueKind: JsonValueKind.Array } payments) return list;
        foreach (var p in payments.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Object))
        {
            if (Amount(p, "amount") is not { } amount) { warnings.Add($"{who}: pominięto wpłatę bez kwoty."); continue; }
            var pln = Amount(p, "amountPln");
            if (currency != Currencies.Pln && pln is null)
            {
                warnings.Add($"{who}: wpłata {amount.ToString("0.##", CultureInfo.InvariantCulture)} {currency} bez kwoty w zł (ile pobrało z karty) – pominięta.");
                continue;
            }
            list.Add(new ImportPayment(amount, Date(p, "date"), currency == Currencies.Pln ? null : pln));
        }
        return list;
    }

    static string Currency(JsonElement e, string who, List<string> warnings)
    {
        var code = PlanImport.Str(e, "currency").ToUpperInvariant();
        if (code.Length == 0) return Currencies.Pln;
        if (Currencies.IsKnown(code)) return code;
        warnings.Add($"{who}: nieznana waluta „{code}” – wpisuję PLN, popraw po imporcie.");
        return Currencies.Pln;
    }

    static decimal? Amount(JsonElement e, string name) =>
        PlanImport.Prop(e, name) is { ValueKind: JsonValueKind.Number } v && v.TryGetDecimal(out var d) && d > 0 ? Math.Round(d, 2) : null;

    static DateOnly? Date(JsonElement e, string name) =>
        DateOnly.TryParseExact(PlanImport.Str(e, name), DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    static TimeOnly? Time(JsonElement e, string name, string who, List<string> warnings)
    {
        var s = PlanImport.Str(e, name);
        if (s.Length == 0) return null;
        if (TimeOnly.TryParseExact(s, TimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var t)) return t;
        warnings.Add($"Lot {who}: niepoprawna godzina „{s}” – bez godziny.");
        return null;
    }

    static string Code(JsonElement e, string name) => PlanImport.Clip(PlanImport.Str(e, name).ToUpperInvariant(), 4);
}
