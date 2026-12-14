using System.Text.Json;
using Domain;

namespace Api.Endpoints;

// --- Żądania ---
// Id w żądaniach dodających jest opcjonalne: nadaje je przeglądarka (tryb offline). Ponowne wysłanie tego samego
// żądania (np. po zerwanym połączeniu) nie tworzy duplikatu – zwraca stan bieżący.

public record TripInput(string? Name, bool Organized, int PlannedPayers, int Organizers,
    decimal? EurRate = null, decimal? PricePerPerson = null, decimal? TargetProfit = null,
    DateOnly? StartDate = null, DateOnly? EndDate = null, Guid? Id = null);

/// <summary>Pusta nazwa = nazwa rodzaju.</summary>
public record CostInput(Guid CategoryId, string? Name, decimal Amount, bool InEur, bool PerPerson, Guid? Id = null,
    DateOnly? DueDate = null, bool AutoPay = false, string? Currency = null)
{
    /// <summary>Waluta kosztu; stare zmiany z kolejki offline mają tylko InEur.</summary>
    public string EffectiveCurrency => Currency is null ? (InEur ? "EUR" : Domain.Currencies.Pln) : Domain.Currencies.Normalize(Currency);
}

/// <summary>AmountDue = null – obowiązuje cena od osoby wyjazdu. FlightIds = null – loty bez zmian.</summary>
/// <summary>Uczestnik: osoba z bazy (PersonId) albo nowe imię i nazwisko (serwer znajdzie osobę o tym samym nazwisku albo ją doda).</summary>
public record ParticipantInput(string? FullName, decimal? AmountDue, Guid[]? FlightIds = null, Guid? Id = null, string? InsurancePolicy = null,
    Guid? PersonId = null, bool? Organizer = null, string? BookingCode = null);

/// <summary>Osoba. Pesel / Number dokumentu: null – bez zmian (nie odsłonięte), "" – usuń.</summary>
public record PersonInput(string? FirstName, string? LastName, DateOnly? BirthDate, string? Pesel, string? Phone, string? Note,
    DocumentInput[]? Documents, Guid? Id = null);

public record DocumentInput(Guid? Id, string? Kind, string? Number, DateOnly? ExpiresOn);

/// <summary>Osoba bez danych wrażliwych (zamiast PESEL-u i numerów – czy są wpisane).</summary>
public record PersonDto(Guid Id, string FirstName, string LastName, string FullName, DateOnly? BirthDate, string Phone, string Note,
    bool HasPesel, IEnumerable<DocumentDto> Documents, IEnumerable<PersonTripDto> Trips);

public record DocumentDto(Guid Id, string Kind, DateOnly? ExpiresOn, bool HasNumber);
public record PersonTripDto(Guid Id, string Name, PeriodDto Period);
public record PersonSecretDto(string Pesel, IEnumerable<DocumentSecretDto> Documents);
public record DocumentSecretDto(Guid Id, string Number);

public record FlightInput(string? Number, string? Airline, string? FromCode, string? FromCity, string? ToCode, string? ToCity,
    DateOnly? DepartureDate, TimeOnly? DepartureTime, DateOnly? ArrivalDate, TimeOnly? ArrivalTime, Guid? Id = null);

/// <summary>Rezerwacja: numer, osoby i loty (bez lotów – wszystkie loty wyjazdu).</summary>
public record BookingInput(string? Code, string? Note, Guid[]? ParticipantIds, Guid[]? FlightIds, Guid? Id = null);

public record BookingDto(Guid Id, string Code, string Note, IEnumerable<Guid> ParticipantIds, IEnumerable<Guid> FlightIds,
    IEnumerable<string> People);

/// <summary>Rezerwacja przy locie: numer i liczba osób.</summary>
public record FlightBookingDto(string Code, int People);

/// <summary>Ubezpieczenie grupowe wyjazdu – wszystkie pola opcjonalne.</summary>
public record InsuranceInput(string? Company, string? Policy, string? Phone);

public record FlightLookupInput(string? Number, DateOnly? Date);

/// <summary>Hotel. Rooms = null – pokoje bez zmian; [] – bez pokoi (cena wpisana ręcznie w Price).</summary>
public record HotelInput(string? Name, string? Address, string? City, DateOnly? CheckIn, DateOnly? CheckOut,
    double? Latitude, double? Longitude, string? MapsUrl, Guid? Id = null,
    decimal? Price = null, string? Currency = null, RoomInput[]? Rooms = null);

public record RoomInput(Guid? Id, string? Name, int Beds, string? Description, decimal? Price, Guid[]? ParticipantIds);

public record PlaceSearchInput(string? Query);

/// <summary>Kind: sightseeing | food | activity | transport | other. Date = null – „Do zaplanowania”.</summary>
public record PlanItemInput(DateOnly? Date, TimeOnly? Time, string? Title, string? Description, string? Kind,
    int? DurationMinutes, string? PlaceName, string? Address, double? Latitude, double? Longitude, string? Link, Guid? Id = null);

/// <summary>Delta: -1 – w górę, +1 – w dół.</summary>
public record MoveInput(int Delta);

/// <summary>PaidOn = null – dzisiaj.</summary>
/// <summary>Wpłata; AmountPln – tylko wpłata na koszt w obcej walucie: ile faktycznie zapłacono w zł (wymagane).</summary>
/// <summary>Udostępnianie wyjazdu: limit miejsc, cena dla gości (tylko informacja), „Pokaż gościom”, „Budżet potwierdzony”; Signed – zapisani bez organizatorów.</summary>
public record GuestInfoDto(int MaxPeople, decimal? GuestPrice, bool ShowToGuests, bool BudgetConfirmed, int Signed,
    string Included = "", string Excluded = "", string? Document = null, DateOnly? SignupDeadline = null, decimal? Deposit = null, DateOnly? DepositDue = null);
public record GuestInfoInput(int MaxPeople, decimal? GuestPrice, bool ShowToGuests, bool BudgetConfirmed,
    string? Included = null, string? Excluded = null, string? Document = null, DateOnly? SignupDeadline = null, decimal? Deposit = null, DateOnly? DepositDue = null);

/// <summary>Motyw ilustracji: Theme – używany (ręczny albo dobrany), Chosen – wybrany ręcznie (null = sam).</summary>
public record ThemeDto(string Theme, string? Chosen)
{
    public static ThemeDto From(Trip t) => new(Name(TripThemes.For(t)), t.Theme is { } c ? Name(c) : null);
    public static string Name(TripTheme t) => TripDetails.CamelName(t);
}
public record ThemeInput(string? Theme);

/// <summary>„Sprawdź cenę” / „Ustaw dla wszystkich”: cena od osoby; OverrideIndividual – także zamiast kwot indywidualnych.</summary>
public record PriceInput(decimal Price, bool OverrideIndividual = false);

/// <summary>Podgląd ceny: podsumowanie przy tej cenie (nic nie zapisuje) i ilu płacących ma kwotę indywidualną.</summary>
public record PricePreviewDto(Summary Summary, int IndividualCount);

public record PaymentInput(decimal Amount, DateOnly? PaidOn, Guid? Id = null, decimal? AmountPln = null);

public record CategoryInput(string? Name, Guid? Id = null);

// --- Odpowiedzi (wszystkie liczby wyliczone w Domain) ---

/// <summary>DaysUntil – ile dni do wyjazdu (tylko nadchodzące; 0 – dziś), liczy Domain.</summary>
public record TripListItem(Guid Id, string Name, bool Organized, Summary Summary, PeriodDto Period, CheckInAlertDto? CheckIn = null,
    int? DaysUntil = null, int? Signed = null, int? MaxPeople = null, string Theme = "city");

/// <summary>Znaczek na liście wyjazdów: najpilniejsze przypomnienie o odprawie (Open – odprawa już otwarta).</summary>
public record CheckInAlertDto(string Text, bool Open)
{
    public static CheckInAlertDto? From(Trip t, DateTime now) =>
        CheckIns.Reminders(t, now).FirstOrDefault() is { } r ? new(r.ShortText, r.Flight.State == CheckInState.Open) : null;
}

/// <summary>Checklista odpraw jednego lotu.</summary>
public record FlightCheckInsDto(Guid FlightId, string Number, string RouteText, string TimeText, DateTime OpensAt, int OpensBeforeHours,
    string State, string StatusText, int Pending, IEnumerable<CheckInPersonDto> People);
public record CheckInPersonDto(Guid ParticipantId, string FullName, bool Done, string? DoneBy, DateTimeOffset? DoneAt, bool HasPass);
public record CheckInReminderDto(Guid FlightId, string Text, bool Open);
/// <summary>Daty wyjazdu (ustawione albo z lotów i hoteli) i stan: upcoming, ongoing, past, noDates.</summary>
public record PeriodDto(DateOnly? Start, DateOnly? End, string Status)
{
    public static PeriodDto From(TripPeriod p) => new(p.Start, p.End, TripDetails.CamelName(p.Status));
}

public record TripDetails(Guid Id, string Name, bool Organized, int PlannedPayers, int Organizers,
    decimal PricePerPerson, decimal TargetProfit, Summary Summary,
    IEnumerable<CostDto> Costs, IEnumerable<ParticipantDto> Participants,
    IEnumerable<FlightDto> Flights, IEnumerable<HotelDto> Hotels,
    DateOnly? StartDate, DateOnly? EndDate, DateOnly? SuggestedStart, DateOnly? SuggestedEnd,
    IEnumerable<DateOnly> Days, IEnumerable<PlanItemDto> PlanItems, ToPayDto ToPay, IEnumerable<DayRouteDto> DayRoutes,
    PeriodDto Period, IEnumerable<RateDto> Rates, IEnumerable<string> MissingRates, IEnumerable<CurrencyDto> Currencies,
    InsuranceDto Insurance, IEnumerable<BookingDto> Bookings,
    IEnumerable<FlightCheckInsDto> CheckIns, IEnumerable<CheckInReminderDto> CheckInReminders,
    GuestInfoDto Guests,
    ThemeDto Theme,
    MeetingDto? Meeting = null, IEnumerable<AnnouncementDto>? Announcements = null,
    string Packing = "", IEnumerable<string>? PackingSuggestions = null, IEnumerable<TicketDto>? Tickets = null)
{
    public static TripDetails From(Trip t, IReadOnlyCollection<CostCategory> categories, DateOnly today, DateTime now) => new(
        t.Id, t.Name, t.Organized, t.PlannedPayers, t.Organizers, t.PricePerPerson, t.TargetProfit,
        TripCalculator.Summarize(t),
        TripCalculator.SortedCosts(t, categories).Select(l =>
        {
            var b = TripCalculator.CostBalance(l.Cost, t);
            return new CostDto(
                l.Cost.Id, l.Cost.CategoryId, categories.FirstOrDefault(c => c.Id == l.Cost.CategoryId)?.Name ?? "",
                l.Cost.Name, l.Cost.Amount, l.Cost.Currency, l.Cost.PerPerson, l.UnitPln, l.Multiplier, l.TotalPln,
                b.Total, b.Paid, b.Remaining, b.PaidPln, b.RemainingPln,
                l.Cost.Payments.OrderBy(x => x.PaidOn).Select(x => new PaymentDto(x.Id, x.Amount, x.PaidOn,
                    l.Cost.Currency == Domain.Currencies.Pln ? null : x.AmountPln)),
                l.Cost.DueDate, l.Cost.AutoPay, Camel(CostSchedule.State(l.Cost, t, today)), l.Cost.HotelId);
        }),
        t.Participants.OrderBy(p => p.FullName, StringComparer.Create(new("pl-PL"), true)).Select(p =>
        {
            var b = TripCalculator.Balance(p, t);
            return new ParticipantDto(p.Id, p.FullName, p.AmountDue, b.Due, b.Paid, b.Remaining,
                p.Payments.OrderBy(x => x.PaidOn).Select(x => new PaymentDto(x.Id, x.Amount, x.PaidOn)),
                TripPlan.SortedFlights(t).Where(f => p.Flights.Any(x => x.Id == f.Id)).Select(f => f.Id), p.InsurancePolicy,
                Domain.Bookings.ForParticipant(t, p).Select(b => b.Code), p.PersonId,
                p.Person is { } person ? People.CheckInIssues(person, TripPeriod.Of(t, today).End, today) : [], p.Organizer);
        }),
        TripPlan.SortedFlights(t).Select(f => new FlightDto(f.Id, f.Number, f.Airline, f.FromCode, f.FromCity, f.ToCode, f.ToCity,
            f.DepartureDate, f.DepartureTime, f.ArrivalDate, f.ArrivalTime,
            TripPlan.FlightTime(f), TripPlan.Route(f), TripPlan.FlightLink(f),
            TripPlan.Passengers(t, f).Select(p => p.FullName),
            Domain.Bookings.ForFlight(t, f).Select(b => new FlightBookingDto(b.Code, b.Participants.Count)),
            Domain.Bookings.MissingOn(t, f).Select(p => p.FullName),
            Domain.Airport.ForPassengers(t, f).Select(a => new AirportNoteDto(a.Info.Text, a.Info.IsConnection, a.Info.BeAtDate, a.Info.BeAt, a.Names)))),
        TripPlan.SortedHotels(t).Select(h => new HotelDto(h.Id, h.Name, h.Address, h.City, h.CheckIn, h.CheckOut,
            h.Latitude, h.Longitude, h.MapsUrl, TripPlan.FullAddress(h), TripPlan.MapsLink(h),
            h.Price, h.Currency, Domain.Hotels.Total(h),
            Domain.Hotels.SortedRooms(h).Select(r => new RoomDto(r.Id, r.Name, r.Beds, r.Description, r.Price,
                r.Participants.OrderBy(p => p.FullName).Select(p => p.Id), r.Participants.OrderBy(p => p.FullName).Select(p => p.FullName))),
            Domain.Hotels.RoomIssues(h), Domain.Hotels.WithoutRoom(t, h).Select(p => p.FullName),
            t.Costs.FirstOrDefault(c => c.HotelId == h.Id)?.Id)),
        t.StartDate, t.EndDate, Itinerary.SuggestedDates(t).Start, Itinerary.SuggestedDates(t).End,
        Itinerary.Days(t),
        t.PlanItems.OrderBy(i => i.Date ?? DateOnly.MaxValue).ThenBy(i => i.Order).Select(PlanItemDto.From),
        ToPayDto.From(CostSchedule.ToPay(t, today)),
        Itinerary.Days(t).Select(d => DayRoute.For(t, d)).Where(r => r.Link is not null)
            .Select(r => new DayRouteDto(r.Date, r.Link!, r.Stops.Count, r.Skipped)),
        PeriodDto.From(TripPeriod.Of(t, today)),
        Domain.Currencies.All.Join(t.Rates, c => c.Code, r => r.Code,
            (c, r) => new RateDto(c.Code, c.Name, c.Symbol, r.Rate, r.NbpDate, Domain.Currencies.Used(t).Contains(c.Code))),
        Domain.Currencies.Missing(t),
        Domain.Currencies.All.Select(c => new CurrencyDto(c.Code, c.Name, c.Symbol, c.Popular)),
        new InsuranceDto(t.Insurance.Company, t.Insurance.Policy, t.Insurance.Phone),
        Domain.Bookings.Sorted(t).Select(b => new BookingDto(b.Id, b.Code, b.Note,
            b.Participants.OrderBy(p => p.FullName).Select(p => p.Id),
            TripPlan.SortedFlights(t).Where(f => b.Flights.Any(x => x.Id == f.Id)).Select(f => f.Id),
            b.Participants.Select(p => p.FullName).OrderBy(n => n))),
        Domain.CheckIns.Checklist(t, now).Select(x => new FlightCheckInsDto(x.Flight.Id, x.Flight.Number, TripPlan.Route(x.Flight),
            TripPlan.FlightTime(x.Flight), x.OpensAt, x.OpensBeforeHours, Camel(x.State), x.StatusText, x.Pending,
            x.People.Select(p => new CheckInPersonDto(p.Participant.Id, p.Participant.FullName, p.CheckIn is not null,
                p.CheckIn is { } c ? Camel(c.DoneBy) : null, p.CheckIn?.DoneAt, p.PassAvailable)))),
        Domain.CheckIns.Reminders(t, now).Select(r => new CheckInReminderDto(r.Flight.Flight.Id, r.Text, r.Flight.State == CheckInState.Open)),
        new GuestInfoDto(t.MaxPeople, t.GuestPrice, t.ShowToGuests, t.BudgetConfirmed, Domain.Guests.Signed(t),
            t.IncludedText, t.ExcludedText, DocumentNames.Name(t.RequiredDocument), t.SignupDeadline, t.Deposit, t.DepositDue),
        ThemeDto.From(t),
        MeetingDto.From(t),
        Meetings.Sorted(t).Select(a => new AnnouncementDto(a.Id, a.Text, a.CreatedAt, Meetings.WhatsApp(t, a))),
        t.PackingText, Domain.Packing.Suggestions(t),
        t.Tickets.OrderBy(x => x.ParticipantId is null ? "" : t.Participants.FirstOrDefault(p => p.Id == x.ParticipantId)?.FullName).ThenBy(x => x.Title)
            .Select(x => new TicketDto(x.Id, x.Title, x.ParticipantId, x.ParticipantId is null ? null : t.Participants.FirstOrDefault(p => p.Id == x.ParticipantId)?.FullName,
                x.ContentType, x.Size, x.UploadedAt)));

    static string Camel<T>(T e) where T : Enum { var s = e.ToString(); return char.ToLowerInvariant(s[0]) + s[1..]; }
    internal static string CamelName<T>(T e) where T : Enum => Camel(e);
}

/// <summary>„Do opłacenia”: nieopłacone koszty w kolejności (grupy, terminy) i sumy w zł.</summary>
public record ToPayDto(IEnumerable<ToPayItemDto> Items, decimal AutoPln, decimal ManualPln, decimal TotalPln)
{
    public static ToPayDto From(ToPayList l) => new(
        l.Items.Select(i => new ToPayItemDto(i.Cost.Id, TripDetails.CamelName(i.Group), CostSchedule.GroupTitle(i.Group))),
        l.AutoPln, l.ManualPln, l.TotalPln);
}

public record ToPayItemDto(Guid CostId, string Group, string GroupTitle);

/// <summary>Trasa dnia w Mapach Google (Skipped – przystanki, które nie zmieściły się w linku).</summary>
public record DayRouteDto(DateOnly Date, string Link, int Stops, int Skipped);

public record CostDto(Guid Id, Guid CategoryId, string CategoryName, string Name, decimal Amount, string Currency,
    bool PerPerson, decimal UnitPln, int Multiplier, decimal TotalPln,
    decimal Total, decimal Paid, decimal Remaining, decimal PaidPln, decimal RemainingPln, IEnumerable<PaymentDto> Payments,
    DateOnly? DueDate, bool AutoPay, string PayState, Guid? HotelId = null);

/// <summary>Zmiana daty wpłaty (np. „opłacone” zaznaczone z listy dostało dzisiejszą datę).</summary>
/// <summary>Zmiana wpłaty: data i (przy koszcie w obcej walucie) kwota zapłacona w zł.</summary>
public record PaymentDateInput(DateOnly? PaidOn, decimal? AmountPln = null);

/// <summary>„Opłacone w całości” – wpłata na całą resztę w podanym dniu.</summary>
public record PayRestInput(DateOnly? PaidOn, Guid? Id = null, decimal? AmountPln = null);

public record ParticipantDto(Guid Id, string FullName, decimal? AmountDue, decimal Due, decimal Paid,
    decimal Remaining, IEnumerable<PaymentDto> Payments, IEnumerable<Guid> FlightIds, string InsurancePolicy,
    IEnumerable<string> BookingCodes, Guid? PersonId, IEnumerable<string> CheckIn, bool Organizer);

/// <summary>Lot z gotowymi tekstami (czas, trasa), linkiem do Flightradar24 i lecącymi uczestnikami.</summary>
public record FlightDto(Guid Id, string Number, string Airline, string FromCode, string FromCity, string ToCode, string ToCity,
    DateOnly DepartureDate, TimeOnly? DepartureTime, DateOnly? ArrivalDate, TimeOnly? ArrivalTime,
    string TimeText, string RouteText, string Link, IEnumerable<string> Passengers,
    IEnumerable<FlightBookingDto> Bookings, IEnumerable<string> WithoutBooking, IEnumerable<AirportNoteDto> Airport);

/// <summary>„Na lotnisku najpóźniej o…” albo „Przesiadka: …” – dla wskazanych osób (puste – dla wszystkich).</summary>
public record AirportNoteDto(string Text, bool IsConnection, DateOnly? BeAtDate, TimeOnly? BeAt, IEnumerable<string> Names);

public record InsuranceDto(string Company, string Policy, string Phone);

public record HotelDto(Guid Id, string Name, string Address, string City, DateOnly? CheckIn, DateOnly? CheckOut,
    double? Latitude, double? Longitude, string? MapsUrl, string FullAddress, string MapsLink,
    decimal? Price, string Currency, decimal? Total, IEnumerable<RoomDto> Rooms, IEnumerable<string> RoomIssues,
    IEnumerable<string> WithoutRoom, Guid? CostId);

public record RoomDto(Guid Id, string Name, int Beds, string Description, decimal? Price, IEnumerable<Guid> ParticipantIds,
    IEnumerable<string> People);

/// <summary>Wynik wyszukiwania z linkiem do pinezki (do sprawdzenia przed wyborem).</summary>
public record PlaceDto(string Name, string Address, string City, double Latitude, double Longitude, string MapsLink);

public record MessageDto(string Text);

// --- Atrakcje w pobliżu ---

public record NearbyKindDto(string Key, string Label);

public record NearbyOriginDto(string Label, double Latitude, double Longitude, string Source);

/// <summary>Skąd można szukać (pierwszy = hotel na dany dzień), dostępne rodzaje i promienie.</summary>
public record NearbySetupDto(IEnumerable<NearbyOriginDto> Origins, IEnumerable<NearbyKindDto> Kinds, IEnumerable<int> RadiusesKm);

public record NearbyInput(double? Latitude, double? Longitude, int? RadiusKm, string[]? Kinds);

public record NearbyResultDto(string Name, string Address, double Latitude, double Longitude, string Kind, string KindLabel,
    string PlanKind, double DistanceKm, string DistanceText, bool InPlan, string? Website, string? OpeningHours, string MapsLink,
    string? Description = null, string? WikiLang = null, string? WikiTitle = null);

/// <summary>Opis z Wikipedii (wstęp artykułu, miniaturka, link).</summary>
public record WikiSummaryDto(string Title, string Extract, string? ImageUrl, string Url);

public record PlanItemDto(Guid Id, DateOnly? Date, TimeOnly? Time, int Order, string Title, string Description, string Kind,
    int? DurationMinutes, string PlaceName, string Address, double? Latitude, double? Longitude, string? Link, string? MapsLink)
{
    public static string KindName(PlanItemKind k) => JsonNamingPolicy.CamelCase.ConvertName(k.ToString());

    public static PlanItemDto From(PlanItem i) => new(i.Id, i.Date, i.Time, i.Order, i.Title, i.Description, KindName(i.Kind),
        i.DurationMinutes, i.PlaceName, i.Address, i.Latitude, i.Longitude, i.Link, Itinerary.MapsLink(i));
}

/// <summary>AmountPln – przy wpłacie na koszt w obcej walucie: ile zapłacono w zł.</summary>
public record PaymentDto(Guid Id, decimal Amount, DateOnly PaidOn, decimal? AmountPln = null);

public record CategoryDto(Guid Id, string Name, bool BuiltIn, bool InUse);

// --- Plan od Claude (prompt i import) ---

public record PlanPromptInput(string? Wishes);
public record PlanImportInput(string? Text, bool Replace = false, bool Pins = true);

/// <summary>Import lotów, uczestników, hoteli i kosztów z odpowiedzi Claude – podgląd; zapis robi aplikacja zwykłymi zmianami.</summary>
public record TripImportInput(string? Text);
public record TripImportDto(IEnumerable<ImportFlight> Flights, IEnumerable<ImportParticipant> Participants,
    IEnumerable<ImportHotel> Hotels, IEnumerable<ImportCost> Costs, IEnumerable<string> Warnings)
{
    public static TripImportDto From(TripImportResult r) => new(r.Flights, r.Participants, r.Hotels, r.Costs, r.Warnings);
}
public record ImportedItemDto(DateOnly? Date, TimeOnly? Time, string Title, string Kind, int? DurationMinutes,
    string PlaceName, string Address, string Description, string? Link)
{
    public static ImportedItemDto From(ImportedItem i) => new(i.Date, i.Time, i.Title, TripDetails.CamelName(i.Kind),
        i.DurationMinutes, i.PlaceName, i.Address, i.Description, i.Link);
}
public record ImportPreviewDto(IEnumerable<ImportedItemDto> Items, IEnumerable<string> Warnings);
/// <summary>Po imporcie: szczegóły wyjazdu, ile punktów dodano, ile dostało pinezkę i uwagi.</summary>
public record ImportDoneDto(TripDetails Trip, int Added, int Pinned, IEnumerable<string> Warnings);

// --- Waluty ---

public record NbpRefreshInput(string[]? Codes = null);
public record RateInput(decimal? Rate);
/// <summary>Kurs waluty w wyjeździe; NbpDate null – wpisany ręcznie; InUse – waluta użyta w kosztach.</summary>
public record RateDto(string Code, string Name, string Symbol, decimal Rate, DateOnly? NbpDate, bool InUse);
public record CurrencyDto(string Code, string Name, string Symbol, bool Popular);

public static class DocumentNames
{
    public static string? Name(Domain.TravelDocument? d) => d switch { Domain.TravelDocument.IdCard => "idCard", Domain.TravelDocument.Passport => "passport", _ => null };
    public static Domain.TravelDocument? Parse(string? s) => s switch { "idCard" => Domain.TravelDocument.IdCard, "passport" => Domain.TravelDocument.Passport, _ => null };
}

/// <summary>Zbiórka: pola do edycji i gotowy tekst „śr. 16.06, 12:30 · Lotnisko Chopina” z linkiem do mapy.</summary>
public record MeetingDto(string Place, DateOnly? Date, TimeOnly? Time, string Note, string? Text, string? MapsLink)
{
    public static MeetingDto From(Domain.Trip t) => new(t.MeetingPlace, t.MeetingDate, t.MeetingTime, t.MeetingNote, Domain.Meetings.Text(t), Domain.Meetings.MapsLink(t));
}

public record MeetingInput(string? Place, DateOnly? Date, TimeOnly? Time, string? Note);
public record AnnouncementDto(Guid Id, string Text, DateTimeOffset CreatedAt, string WhatsApp);
public record AnnouncementInput(string? Text, Guid? Id = null);
public record PackingInput(string? Text);
/// <summary>Bilet / voucher: dla osoby (ParticipantId) albo dla wszystkich (null).</summary>
public record TicketDto(Guid Id, string Title, Guid? ParticipantId, string? ParticipantName, string ContentType, int Size, DateTimeOffset UploadedAt);
