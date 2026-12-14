using Api.Data;
using Domain;
using Microsoft.EntityFrameworkCore;

namespace Api.Endpoints;

/// <summary>
/// Bilety i vouchery: organizator wgrywa plik dla jednej osoby albo dla wszystkich uczestników; uczestnik w panelu
/// pobiera tylko swoje i wspólne. Pliki dostępne do 36 h po powrocie, potem kasowane (jak karty pokładowe).
/// </summary>
public static class TicketEndpoints
{
    public static void MapTicketEndpoints(this WebApplication app)
    {
        var g = app.MapGroup("/api/trips/{tripId:guid}/tickets");

        // Plik w treści żądania; tytuł i osoba w adresie (?title=…&participantId=…; bez osoby – dla wszystkich).
        g.MapPost("/", async (Guid tripId, string? title, Guid? participantId, HttpRequest req, Db db, TimeProvider clock) =>
        {
            if (await db.LoadTrip(tripId) is not { } t) return Validation.NotFound("wyjazd");
            var name = (title ?? "").Trim();
            var v = new Validation();
            if (name.Length == 0) v.Error("title", "Podaj nazwę, np. „Bilet: Polska – Serbia”.");
            else if (name.Length > Tickets.MaxTitle) v.Error("title", $"Najwyżej {Tickets.MaxTitle} znaków.");
            if (participantId is { } pid && t.Participants.All(p => p.Id != pid)) v.Error("participantId", "Tej osoby nie ma na wyjeździe.");
            if (!v.IsValid) return v.Problem();
            if (!Tickets.Available(t, db.Now))
                return Results.Problem(statusCode: 400, title: "Wyjazd się skończył – bilety są już usuwane.");
            if (await ReadFile(req) is not { } data) return TooBig();
            if (BoardingPassFile.ContentType(data) is not { } type)
                return Results.Problem(statusCode: 400, title: "Bilet musi być plikiem PDF albo zdjęciem (JPG, PNG, WEBP).");

            var ticket = new TripTicket { Title = name, ParticipantId = participantId, ContentType = type, Size = data.Length, UploadedAt = clock.GetUtcNow() };
            t.Tickets.Add(ticket);
            db.TicketFiles.Add(new TicketFileData { Id = ticket.Id, Data = data });
            await db.SaveChangesAsync();
            return Results.Ok(await db.Details(t));
        }).DisableAntiforgery().RequireRateLimiting(CheckInEndpoints.UploadLimit);

        g.MapGet("/{id:guid}", async (Guid tripId, Guid id, Db db, HttpContext ctx) =>
        {
            if (await db.LoadTrip(tripId) is not { } t || t.Tickets.FirstOrDefault(x => x.Id == id) is not { } k) return Validation.NotFound("bilet");
            return await Download(db, t, k, ctx);
        });

        g.MapDelete("/{id:guid}", async (Guid tripId, Guid id, Db db) =>
        {
            if (await db.LoadTrip(tripId) is not { } t || t.Tickets.FirstOrDefault(x => x.Id == id) is not { } k) return Validation.NotFound("bilet");
            t.Tickets.Remove(k);
            db.Remove(k);   // plik znika kaskadowo
            await db.SaveChangesAsync();
            return Results.Ok(await db.Details(t));
        });

        // Panel: tylko bilet tej osoby albo wspólny, z wyjazdu, na który jest zapisana.
        app.MapGet("/api/panel/{token}/trips/{tripId:guid}/tickets/{id:guid}", async (string token, Guid tripId, Guid id, Db db, HttpContext ctx) =>
        {
            var none = Results.Problem(statusCode: 404, title: "Nie znaleziono biletu albo link jest nieaktywny.");
            if (await PanelEndpoints.Find(db, token) is not { } person || await db.LoadTrip(tripId) is not { } t) return none;
            if (t.Participants.FirstOrDefault(p => p.PersonId == person.Id) is not { } me) return none;
            if (Tickets.For(t, me, db.Now).FirstOrDefault(x => x.Id == id) is not { } k) return none;
            return await Download(db, t, k, ctx);
        }).AllowAnonymous();
    }

    static async Task<byte[]?> ReadFile(HttpRequest req)
    {
        if (req.ContentLength > BoardingPassFile.MaxBytes) return null;
        using var ms = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await req.Body.ReadAsync(buffer)) > 0)
        {
            ms.Write(buffer, 0, read);
            if (ms.Length > BoardingPassFile.MaxBytes) return null;
        }
        return ms.ToArray();
    }

    static IResult TooBig() => Results.Problem(statusCode: 400, title: "Plik jest za duży – najwyżej 5 MB.");

    static async Task<IResult> Download(Db db, Trip t, TripTicket k, HttpContext ctx)
    {
        if (!Tickets.Available(t, db.Now) || await db.TicketFiles.AsNoTracking().FirstOrDefaultAsync(x => x.Id == k.Id) is not { } file)
            return Results.Problem(statusCode: 404, title: "Brak pliku.");
        ctx.Response.Headers.ContentDisposition = $"inline; filename=\"{Tickets.FileName(k)}\"";
        ctx.Response.Headers.CacheControl = "private, no-store";
        ctx.Response.Headers["Content-Security-Policy"] = "sandbox; default-src 'none'; img-src 'self'; style-src 'unsafe-inline'";
        return Results.Bytes(file.Data, k.ContentType);
    }

    /// <summary>Usuwa bilety wyjazdów, którym minął termin (36 h po powrocie). Zwraca liczbę usuniętych.</summary>
    public static async Task<int> Cleanup(Db db, CancellationToken ct = default)
    {
        var trips = await db.Trips.Include(t => t.Flights).Include(t => t.Hotels).Include(t => t.PlanItems).Include(t => t.Tickets)
            .Where(t => t.Tickets.Any()).AsSplitQuery().ToListAsync(ct);
        var removed = 0;
        foreach (var t in trips.Where(t => !Tickets.Available(t, db.Now)))
        {
            removed += t.Tickets.Count;
            db.RemoveRange(t.Tickets);
        }
        await db.SaveChangesAsync(ct);
        return removed;
    }
}
