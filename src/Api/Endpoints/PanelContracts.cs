using Domain;

namespace Api.Endpoints;

// Panel uczestnika (osobisty link): osobny, okrojony zestaw danych – nigdy kosztów, zysku, cudzych kwot, PESEL-u,
// numerów dokumentów ani numerów rezerwacji innych osób. Własna dopłata tylko po „Budżet potwierdzony” (ToPay).
// OtherTrips – wyjazdy, na które osoba się nie zapisała (to samo co widzi gość).

public record PanelDto(string FirstName, string FullName, OrganizerDto Organizer, IEnumerable<PanelDocumentDto> Documents,
    PanelTripDto? Nearest, IEnumerable<PanelTripDto> Upcoming, IEnumerable<PanelTripDto> History, IEnumerable<GuestTripDto> OtherTrips);

/// <summary>Własna dopłata: Confirmed=false – „do potwierdzenia” (bez liczb); null – organizator.</summary>
public record PanelToPayDto(bool Confirmed, decimal? Remaining, decimal? Paid);

/// <summary>Strona gościa: kontakt organizatora i wyjazdy (bez imion, lotów, kosztów i budżetu).</summary>
public record GuestDto(OrganizerDto Organizer, IEnumerable<GuestTripDto> Trips);

public record GuestTripDto(Guid Id, string Name, PeriodDto Period, int? DaysUntil, IEnumerable<string> Cities, IEnumerable<string> Hotels,
    decimal? GuestPrice, int Signed, int MaxPeople, bool Full, string Theme,
    string? Availability = null, bool Urgent = false, string? DeadlineText = null, string? DepositText = null)
{
    public static GuestTripDto From(GuestTrip g) => new(g.Trip.Id, g.Trip.Name, PeriodDto.From(g.Period), g.DaysUntil, g.Cities, g.Hotels,
        g.Price, g.Signed, g.MaxPeople, g.Full, ThemeDto.Name(TripThemes.For(g.Trip)), g.Availability, g.Urgent, g.DeadlineText, g.DepositText);
}

public record GuestDayDto(DateOnly Date, IEnumerable<string> Items);

/// <summary>Strona jednego wyjazdu dla gościa: „co w cenie”, „poza ceną”, dokument, program dni (bez lotów, imion i kosztów).</summary>
public record GuestTripDetailsDto(GuestTripDto Trip, IEnumerable<string> Included, IEnumerable<string> Excluded, string? Document,
    IEnumerable<GuestDayDto> Program)
{
    public static GuestTripDetailsDto From(GuestTrip g) => new(GuestTripDto.From(g), Guests.Lines(g.Trip.IncludedText),
        Guests.Lines(g.Trip.ExcludedText), Guests.DocumentText(g.Trip), Guests.Program(g.Trip).Select(d => new GuestDayDto(d.Date, d.Items)));
}

public record PanelTripDto(Guid Id, string Name, PeriodDto Period, IEnumerable<PanelFlightDto> Flights, IEnumerable<PanelHotelDto> Hotels,
    IEnumerable<string> Companions, InsuranceDto? Insurance, string OwnPolicy,
    IEnumerable<DateOnly> Days, IEnumerable<PlanItemDto> PlanItems, IEnumerable<DayRouteDto> DayRoutes,
    int? DaysUntil, Guid? NextDepartureId, PanelToPayDto? ToPay, string Theme, string? DepositText = null,
    MeetingDto? Meeting = null, IEnumerable<PanelAnnouncementDto>? Announcements = null, IEnumerable<string>? Packing = null,
    IEnumerable<PanelTicketDto>? Tickets = null);

public record PanelTicketDto(Guid Id, string Title, bool Shared, string ContentType);

public record PanelAnnouncementDto(Guid Id, string Text, DateTimeOffset CreatedAt);

public record PanelFlightDto(Guid Id, string Number, string Airline, string FromCode, string FromCity, string ToCode, string ToCity,
    DateOnly DepartureDate, TimeOnly? DepartureTime, DateOnly? ArrivalDate, TimeOnly? ArrivalTime, string TimeText, string RouteText,
    string Link, AirportNoteDto? Airport, IEnumerable<string> BookingCodes, string CheckInUrl, DateTime CheckInOpensAt, bool CheckInOpen,
    int CheckInOpensBeforeHours, bool CheckInDone, bool HasPass, bool CanUploadPass);

public record PanelHotelDto(Guid Id, string Name, string FullAddress, DateOnly? CheckIn, DateOnly? CheckOut,
    double? Latitude, double? Longitude, string MapsLink, PanelRoomDto? MyRoom);

public record PanelRoomDto(string Name, int Beds, string Description, IEnumerable<string> Roommates);
public record PanelDocumentDto(string Kind, DateOnly? ExpiresOn, string? Warning);
public record OrganizerDto(string Name, string Phone, string WhatsApp);
public record OrganizerInput(string? Name, string? Phone);
public record PanelMessageInput(string? Text, Guid? TripId);
public record LinkDto(string Token);
public record MessageItemDto(Guid Id, Guid PersonId, string PersonName, Guid? TripId, string? TripName, string Text,
    DateTimeOffset CreatedAt, bool Read);

public static class PanelMap
{
    public static OrganizerDto Organizer(OrganizerProfile? o) =>
        o is null ? new("", "", "") : new(o.Name, o.Phone, o.Phone.Length > 0 ? OrganizerProfile.WhatsAppNumber(o.Phone) : "");

    public static PanelDto From(Person person, IReadOnlyList<PanelTrip> trips, OrganizerProfile? organizer, DateOnly today,
        IEnumerable<GuestTrip> others, DateTime now)
    {
        PanelTripDto Trip(PanelTrip x) => PanelMap.Trip(x, now);
        var nearest = ParticipantPanel.Nearest(trips);
        return new(person.FirstName, person.FullName, Organizer(organizer),
            ParticipantPanel.Documents(person, nearest, today)
                .Select(d => new PanelDocumentDto(d.Kind == DocumentKind.Passport ? "passport" : "idCard", d.ExpiresOn, d.Warning)),
            nearest is null ? null : Trip(nearest),
            trips.Where(x => x != nearest && x.Period.Status != TripStatus.Past).Select(Trip),
            trips.Where(x => x.Period.Status == TripStatus.Past).Select(Trip),
            others.Select(GuestTripDto.From));
    }

    static PanelTripDto Trip(PanelTrip x, DateTime now)
    {
        var t = x.Trip;
        return new(t.Id, t.Name, PeriodDto.From(x.Period),
            x.Flights.Select(f => new PanelFlightDto(f.Flight.Id, f.Flight.Number, f.AirlineName, f.Flight.FromCode, f.Flight.FromCity,
                f.Flight.ToCode, f.Flight.ToCity, f.Flight.DepartureDate, f.Flight.DepartureTime, f.Flight.ArrivalDate, f.Flight.ArrivalTime,
                TripPlan.FlightTime(f.Flight), TripPlan.Route(f.Flight), TripPlan.FlightLink(f.Flight),
                f.Airport.Text.Length == 0 ? null : new AirportNoteDto(f.Airport.Text, f.Airport.IsConnection, f.Airport.BeAtDate, f.Airport.BeAt, []),
                f.BookingCodes, f.CheckInUrl, f.CheckInOpensAt, f.CheckInOpen,
                CheckIns.OpensBeforeHours(f.Flight), f.CheckIn is not null, f.PassAvailable, f.CanUploadPass)),
            TripPlan.SortedHotels(t).Select(h =>
            {
                var room = x.Rooms.FirstOrDefault(r => r.Hotel == h);
                return new PanelHotelDto(h.Id, h.Name, TripPlan.FullAddress(h), h.CheckIn, h.CheckOut, h.Latitude, h.Longitude,
                    TripPlan.MapsLink(h),
                    room is null ? null : new PanelRoomDto(room.Room.Name, room.Room.Beds, room.Room.Description, room.Roommates));
            }),
            x.Companions,
            t.Insurance.IsEmpty ? null : new InsuranceDto(t.Insurance.Company, t.Insurance.Policy, t.Insurance.Phone),
            x.OwnPolicy,
            Itinerary.Days(t),
            t.PlanItems.Where(i => i.Date is not null).OrderBy(i => i.Date).ThenBy(i => i.Order).Select(PlanItemDto.From),
            Itinerary.Days(t).Select(d => DayRoute.For(t, d)).Where(r => r.Link is not null)
                .Select(r => new DayRouteDto(r.Date, r.Link!, r.Stops.Count, r.Skipped)),
            x.DaysUntil, x.NextDeparture?.Flight.Id,
            Guests.Payment(x.Me, t) is { } pay ? new PanelToPayDto(pay.Confirmed, pay.Remaining, pay.Paid) : null,
            ThemeDto.Name(TripThemes.For(t)), x.Me.Organizer ? null : Guests.DepositText(t),
            Meetings.Has(t) ? MeetingDto.From(t) : null,
            Meetings.Sorted(t).Take(20).Select(a => new PanelAnnouncementDto(a.Id, a.Text, a.CreatedAt)),
            Packing.Items(t),
            Tickets.For(t, x.Me, now).Select(k => new PanelTicketDto(k.Id, k.Title, k.ParticipantId is null, k.ContentType)));
    }
}
