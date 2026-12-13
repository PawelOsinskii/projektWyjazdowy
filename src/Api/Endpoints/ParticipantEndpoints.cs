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
            if (!v.IsValid) return v.Problem();
            var p = new Participant { Id = n.Id ?? Guid.NewGuid(), FullName = n.FullName!.Trim(), AmountDue = n.AmountDue,
                InsurancePolicy = n.InsurancePolicy?.Trim() ?? "" };
            SetFlights(p, n, t);
            t.Participants.Add(p);
            await db.SaveChangesAsync();
            return Results.Ok(await db.Details(t));
        });

        participants.MapPut("/{participantId:guid}", async (Guid tripId, Guid participantId, ParticipantInput n, Db db) =>
        {
            if (await db.LoadTrip(tripId) is not { } t) return Validation.NotFound("wyjazd");
            if (t.Participants.FirstOrDefault(p => p.Id == participantId) is not { } p) return Validation.NotFound("uczestnik");
            var v = Validate(n, t);
            if (!v.IsValid) return v.Problem();
            p.FullName = n.FullName!.Trim();
            p.AmountDue = n.AmountDue;
            p.InsurancePolicy = n.InsurancePolicy?.Trim() ?? "";
            SetFlights(p, n, t);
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
        var v = new Validation().Required("fullName", n.FullName, 200, "Imię i nazwisko")
            .NotNegative("amountDue", n.AmountDue, "Kwota do zapłaty");
        if (n.FlightIds?.Any(id => t.Flights.All(f => f.Id != id)) == true)
            v.Error("flightIds", "Wybrany lot nie należy do tego wyjazdu.");
        if (n.InsurancePolicy?.Trim().Length > 50) v.Error("insurancePolicy", "Numer polisy może mieć najwyżej 50 znaków.");
        return v;
    }

    /// <summary>Przypina uczestnika do wybranych lotów wyjazdu (null – bez zmian).</summary>
    static void SetFlights(Participant p, ParticipantInput n, Trip t)
    {
        if (n.FlightIds is null) return;
        p.Flights.Clear();
        p.Flights.AddRange(t.Flights.Where(f => n.FlightIds.Contains(f.Id)));
    }

    static IResult FamilyTrip() =>
        Results.Problem(statusCode: 400, title: "Wyjazd rodzinny nie ma uczestników ani wpłat.");
}
