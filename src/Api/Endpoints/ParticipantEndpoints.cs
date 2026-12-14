using Microsoft.EntityFrameworkCore;
using Api.Data;
using Domain;

namespace Api.Endpoints;

/// <summary>Uczestnicy i wpłaty – tylko wyjazd organizowany.</summary>
public static class ParticipantEndpoints
{
    public static void MapParticipantEndpoints(this IEndpointRouteBuilder app)
    {
        var participants = app.MapGroup("/api/trips/{tripId:guid}/participants");

        participants.MapPost("/", async (Guid tripId, ParticipantInput n, Db db) =>
        {
            if (await db.LoadTrip(tripId) is not { } t) return Validation.NotFound("wyjazd");
            if (!t.Organized) return FamilyTrip();
            if (await db.Retried<Participant>(t, n.Id, t => t.Participants.Any(p => p.Id == n.Id)) is { } retried) return retried;
            var v = Validate(n, t);
            var person = await FindPerson(n, db, v);
            if (person is not null && t.Participants.Any(x => x.PersonId == person.Id))
                v.Error("fullName", $"{person.FullName} już jest na tym wyjeździe.");
            if (!v.IsValid) return v.Problem();
            var p = new Participant { Id = n.Id ?? Guid.NewGuid(), AmountDue = n.Organizer == true ? null : n.AmountDue,
                InsurancePolicy = n.InsurancePolicy?.Trim() ?? "", Organizer = n.Organizer ?? false };
            Link(p, person!, db);
            SetFlights(p, n, t);
            if (n.BookingCode is not null) Domain.Bookings.Assign(t, p, n.BookingCode);
            t.Participants.Add(p);
            await db.SaveChangesAsync();
            return Results.Ok(await db.Details(t));
        });

        participants.MapPut("/{participantId:guid}", async (Guid tripId, Guid participantId, ParticipantInput n, Db db) =>
        {
            if (await db.LoadTrip(tripId) is not { } t) return Validation.NotFound("wyjazd");
            if (t.Participants.FirstOrDefault(p => p.Id == participantId) is not { } p) return Validation.NotFound("uczestnik");
            var v = Validate(n, t);
            var person = await FindPerson(n, db, v);
            if (person is not null && t.Participants.Any(x => x != p && x.PersonId == person.Id))
                v.Error("fullName", $"{person.FullName} już jest na tym wyjeździe.");
            if (!v.IsValid) return v.Problem();
            Link(p, person!, db);
            if (n.Organizer is { } organizer) p.Organizer = organizer;
            p.AmountDue = p.Organizer ? null : n.AmountDue;
            p.InsurancePolicy = n.InsurancePolicy?.Trim() ?? "";
            SetFlights(p, n, t);
            if (n.BookingCode is not null) Domain.Bookings.Assign(t, p, n.BookingCode);
            await db.SaveChangesAsync();
            return Results.Ok(await db.Details(t));
        });

        participants.MapDelete("/{participantId:guid}", async (Guid tripId, Guid participantId, Db db) =>
        {
            if (await db.LoadTrip(tripId) is not { } t) return Validation.NotFound("wyjazd");
            if (t.Participants.FirstOrDefault(p => p.Id == participantId) is not { } p) return Validation.NotFound("uczestnik");
            t.Participants.Remove(p);
            await db.SaveChangesAsync();
            return Results.Ok(await db.Details(t));
        });

        participants.MapPost("/{participantId:guid}/payments", async (Guid tripId, Guid participantId, PaymentInput n, Db db) =>
        {
            if (await db.LoadTrip(tripId) is not { } t) return Validation.NotFound("wyjazd");
            if (t.Participants.FirstOrDefault(p => p.Id == participantId) is not { } p) return Validation.NotFound("uczestnik");
            if (await db.Retried<Payment>(t, n.Id, _ => p.Payments.Any(x => x.Id == n.Id)) is { } retried) return retried;
            var v = new Validation().Positive("amount", n.Amount, "Kwota wpłaty");
            if (!v.IsValid) return v.Problem();
            p.Payments.Add(new Payment { Id = n.Id ?? Guid.NewGuid(), Amount = n.Amount, PaidOn = n.PaidOn ?? db.Today });
            await db.SaveChangesAsync();
            return Results.Ok(await db.Details(t));
        });

        // „Opłacone w całości” z listy: wpłata na całą resztę (kwota do zapłaty − wpłaty).
        participants.MapPost("/{participantId:guid}/payments/rest", async (Guid tripId, Guid participantId, PayRestInput n, Db db) =>
        {
            if (await db.LoadTrip(tripId) is not { } t) return Validation.NotFound("wyjazd");
            if (t.Participants.FirstOrDefault(p => p.Id == participantId) is not { } p) return Validation.NotFound("uczestnik");
            if (await db.Retried<Payment>(t, n.Id, _ => p.Payments.Any(x => x.Id == n.Id)) is { } retried) return retried;
            var remaining = TripCalculator.Balance(p, t).Remaining;
            if (remaining == 0) return new Validation().Error("paidOn", "Uczestnik ma już wszystko opłacone.").Problem();
            p.Payments.Add(new Payment { Id = n.Id ?? Guid.NewGuid(), Amount = remaining, PaidOn = n.PaidOn ?? db.Today });
            await db.SaveChangesAsync();
            return Results.Ok(await db.Details(t));
        });

        participants.MapPut("/{participantId:guid}/payments/{paymentId:guid}", async (Guid tripId, Guid participantId, Guid paymentId, PaymentDateInput n, Db db) =>
        {
            if (await db.LoadTrip(tripId) is not { } t) return Validation.NotFound("wyjazd");
            if (t.Participants.FirstOrDefault(p => p.Id == participantId) is not { } p) return Validation.NotFound("uczestnik");
            if (p.Payments.FirstOrDefault(x => x.Id == paymentId) is not { } payment) return Validation.NotFound("wpłata");
            if (n.PaidOn is not { } date) return new Validation().Error("paidOn", "Podaj datę wpłaty.").Problem();
            payment.PaidOn = date;
            await db.SaveChangesAsync();
            return Results.Ok(await db.Details(t));
        });

        participants.MapDelete("/{participantId:guid}/payments/{paymentId:guid}", async (Guid tripId, Guid participantId, Guid paymentId, Db db) =>
        {
            if (await db.LoadTrip(tripId) is not { } t) return Validation.NotFound("wyjazd");
            if (t.Participants.FirstOrDefault(p => p.Id == participantId) is not { } p) return Validation.NotFound("uczestnik");
            if (p.Payments.FirstOrDefault(x => x.Id == paymentId) is not { } payment) return Validation.NotFound("wpłata");
            p.Payments.Remove(payment);
            await db.SaveChangesAsync();
            return Results.Ok(await db.Details(t));
        });
    }

    static Validation Validate(ParticipantInput n, Trip t)
    {
        var v = new Validation().NotNegative("amountDue", n.AmountDue, "Kwota do zapłaty");
        if (Domain.Bookings.Normalize(n.BookingCode).Length > 20) v.Error("bookingCode", "Numer rezerwacji może mieć najwyżej 20 znaków.");
        if (n.PersonId is null && string.IsNullOrWhiteSpace(n.FullName)) v.Error("fullName", "Wybierz osobę z bazy albo wpisz imię i nazwisko.");
        else if (n.FullName?.Trim().Length > 200) v.Error("fullName", "Imię i nazwisko może mieć najwyżej 200 znaków.");
        if (n.FlightIds?.Any(id => t.Flights.All(f => f.Id != id)) == true)
            v.Error("flightIds", "Wybrany lot nie należy do tego wyjazdu.");
        if (n.InsurancePolicy?.Trim().Length > 50) v.Error("insurancePolicy", "Numer polisy może mieć najwyżej 50 znaków.");
        return v;
    }

    /// <summary>
    /// Osoba uczestnika: wskazana z bazy albo – po imieniu i nazwisku – istniejąca o tym samym nazwisku lub nowa w bazie.
    /// </summary>
    static async Task<Person?> FindPerson(ParticipantInput n, Db db, Validation v)
    {
        if (n.PersonId is { } id)
        {
            var found = await db.People.FindAsync(id);
            if (found is null) v.Error("personId", "Nie znaleziono osoby w bazie.");
            return found;
        }
        if (string.IsNullOrWhiteSpace(n.FullName)) return null;
        var key = People.NameKey(n.FullName);
        var all = await db.People.ToListAsync();
        if (all.FirstOrDefault(x => People.NameKey(x.FullName) == key) is { } same) return same;
        var (first, last) = People.SplitName(n.FullName);
        var created = new Person { FirstName = first, LastName = last };
        PanelEndpoints.Renew(created);
        db.People.Add(created);
        return created;
    }

    static void Link(Participant p, Person person, Db db)
    {
        p.Person = person;
        p.PersonId = person.Id;
        p.FullName = person.FullName;
    }

    /// <summary>Przypina uczestnika do wybranych lotów wyjazdu (null – bez zmian).</summary>
    static void SetFlights(Participant p, ParticipantInput n, Trip t)
    {
        if (n.FlightIds is null) return;
        p.Flights.Clear();
        p.Flights.AddRange(t.Flights.Where(f => n.FlightIds.Contains(f.Id)));
        CheckIns.Prune(p);   // odpięty lot – jego odprawa (i karta pokładowa) znika
    }

    static IResult FamilyTrip() =>
        Results.Problem(statusCode: 400, title: "Wyjazd rodzinny nie ma uczestników ani wpłat.");
}
