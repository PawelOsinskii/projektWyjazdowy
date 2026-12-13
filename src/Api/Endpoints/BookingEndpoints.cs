using Api.Data;
using Domain;

namespace Api.Endpoints;

/// <summary>Rezerwacje lotów wyjazdu: numer, osoby, loty.</summary>
public static class BookingEndpoints
{
    public static void MapBookingEndpoints(this WebApplication app)
    {
        var bookings = app.MapGroup("/api/trips/{tripId:guid}/bookings");

        bookings.MapPost("/", async (Guid tripId, BookingInput n, Db db) =>
        {
            if (await db.LoadTrip(tripId) is not { } t) return Validation.NotFound("wyjazd");
            if (await db.Retried<Booking>(t, n.Id, t => t.Bookings.Any(b => b.Id == n.Id)) is { } retried) return retried;
            var v = Validate(n, t, null);
            if (!v.IsValid) return v.Problem();
            var b = new Booking { Id = n.Id ?? Guid.NewGuid() };
            Apply(b, n, t);
            t.Bookings.Add(b);
            await db.SaveChangesAsync();
            return Results.Ok(await db.Details(t));
        });

        bookings.MapPut("/{bookingId:guid}", async (Guid tripId, Guid bookingId, BookingInput n, Db db) =>
        {
            if (await db.LoadTrip(tripId) is not { } t) return Validation.NotFound("wyjazd");
            if (t.Bookings.FirstOrDefault(b => b.Id == bookingId) is not { } b) return Validation.NotFound("rezerwacja");
            var v = Validate(n, t, b);
            if (!v.IsValid) return v.Problem();
            Apply(b, n, t);
            await db.SaveChangesAsync();
            return Results.Ok(await db.Details(t));
        });

        bookings.MapDelete("/{bookingId:guid}", async (Guid tripId, Guid bookingId, Db db) =>
        {
            if (await db.LoadTrip(tripId) is not { } t) return Validation.NotFound("wyjazd");
            if (t.Bookings.FirstOrDefault(b => b.Id == bookingId) is not { } b) return Validation.NotFound("rezerwacja");
            t.Bookings.Remove(b);
            await db.SaveChangesAsync();
            return Results.Ok(await db.Details(t));
        });
    }

    static Validation Validate(BookingInput n, Trip t, Booking? self)
    {
        var code = Bookings.Normalize(n.Code);
        var v = new Validation().Required("code", code, 20, "Numer rezerwacji");
        if (code.Length > 0 && t.Bookings.Any(b => b != self && b.Code == code)) v.Error("code", "Ta rezerwacja już jest w wyjeździe.");
        if (n.Note?.Trim().Length > 200) v.Error("note", "Notatka może mieć najwyżej 200 znaków.");
        if (n.ParticipantIds?.Any(id => t.Participants.All(p => p.Id != id)) == true) v.Error("participantIds", "Wybrana osoba nie należy do tego wyjazdu.");
        if (n.FlightIds?.Any(id => t.Flights.All(f => f.Id != id)) == true) v.Error("flightIds", "Wybrany lot nie należy do tego wyjazdu.");
        return v;
    }

    static void Apply(Booking b, BookingInput n, Trip t)
    {
        b.Code = Bookings.Normalize(n.Code);
        b.Note = n.Note?.Trim() ?? "";
        var people = n.ParticipantIds ?? [];
        var flights = n.FlightIds ?? [];
        b.Participants = t.Participants.Where(p => people.Contains(p.Id)).ToList();
        b.Flights = t.Flights.Where(f => flights.Contains(f.Id)).ToList();
    }
}
