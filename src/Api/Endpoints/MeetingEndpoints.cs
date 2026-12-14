using Api.Data;
using Domain;

namespace Api.Endpoints;

/// <summary>Zbiórka i ogłoszenia dla uczestników (widoczne w panelu).</summary>
public static class MeetingEndpoints
{
    public static void MapMeetingEndpoints(this WebApplication app)
    {
        app.MapPut("/api/trips/{tripId:guid}/meeting", async (Guid tripId, MeetingInput n, Db db) =>
        {
            if (await db.LoadTrip(tripId) is not { } t) return Validation.NotFound("wyjazd");
            var v = new Validation();
            if ((n.Place ?? "").Trim().Length > 300) v.Error("place", "Najwyżej 300 znaków.");
            if ((n.Note ?? "").Trim().Length > 1000) v.Error("note", "Najwyżej 1000 znaków.");
            if (!v.IsValid) return v.Problem();
            t.MeetingPlace = (n.Place ?? "").Trim();
            t.MeetingDate = n.Date;
            t.MeetingTime = n.Time;
            t.MeetingNote = (n.Note ?? "").Trim();
            await db.SaveChangesAsync();
            return Results.Ok(await db.Details(t));
        });

        app.MapPut("/api/trips/{tripId:guid}/packing", async (Guid tripId, PackingInput n, Db db) =>
        {
            if (await db.LoadTrip(tripId) is not { } t) return Validation.NotFound("wyjazd");
            var text = string.Join("\n", Guests.Lines(n.Text));
            if (text.Length > Packing.MaxLength) return new Validation().Error("text", $"Najwyżej {Packing.MaxLength} znaków.").Problem();
            t.PackingText = text;
            await db.SaveChangesAsync();
            return Results.Ok(await db.Details(t));
        });

        app.MapPost("/api/trips/{tripId:guid}/announcements", async (Guid tripId, AnnouncementInput n, Db db, TimeProvider clock) =>
        {
            if (await db.LoadTrip(tripId) is not { } t) return Validation.NotFound("wyjazd");
            if (await db.Retried<Announcement>(t, n.Id, t => t.Announcements.Any(a => a.Id == n.Id)) is { } retried) return retried;
            var v = new Validation().Required("text", n.Text, Meetings.MaxAnnouncementLength, "Ogłoszenie");
            if (!v.IsValid) return v.Problem();
            t.Announcements.Add(new Announcement { Id = n.Id ?? Guid.NewGuid(), Text = n.Text!.Trim(), CreatedAt = clock.GetUtcNow() });
            await db.SaveChangesAsync();
            return Results.Ok(await db.Details(t));
        });

        app.MapDelete("/api/trips/{tripId:guid}/announcements/{id:guid}", async (Guid tripId, Guid id, Db db) =>
        {
            if (await db.LoadTrip(tripId) is not { } t) return Validation.NotFound("wyjazd");
            if (t.Announcements.FirstOrDefault(a => a.Id == id) is { } a) { t.Announcements.Remove(a); await db.SaveChangesAsync(); }
            return Results.Ok(await db.Details(t));
        });
    }
}
