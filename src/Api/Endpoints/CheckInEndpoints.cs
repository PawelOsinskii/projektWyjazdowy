using Api.Data;
using Domain;
using Microsoft.EntityFrameworkCore;

namespace Api.Endpoints;

/// <summary>
/// Odprawy (osobno dla każdej osoby i lotu) i karty pokładowe: checklista organizatora oraz panel uczestnika (po kodzie z linku).
/// Karta pokładowa tylko po odprawie; uczestnik widzi i wgrywa wyłącznie swoje. Karty znikają 36 h po powrocie z wyjazdu.
/// </summary>
public static class CheckInEndpoints
{
    public const string UploadLimit = "upload";

    public static void MapCheckInEndpoints(this WebApplication app)
    {
        // --- Organizator ---
        var flight = app.MapGroup("/api/trips/{tripId:guid}/flights/{flightId:guid}/check-ins");

        // Wszyscy lecący tym lotem odprawieni (odprawa za grupę).
        flight.MapPost("/", async (Guid tripId, Guid flightId, Db db, TimeProvider clock) =>
        {
            if (await Load(db, tripId, flightId) is not var (t, f)) return Validation.NotFound("lot");
            foreach (var p in TripPlan.Passengers(t, f)) CheckIns.Mark(p, f, CheckInBy.Organizer, clock.GetUtcNow());
            await db.SaveChangesAsync();
            return Results.Ok(await db.Details(t));
        });

        flight.MapPost("/{participantId:guid}", async (Guid tripId, Guid flightId, Guid participantId, Db db, TimeProvider clock) =>
        {
            if (await Load(db, tripId, flightId) is not var (t, f)) return Validation.NotFound("lot");
            if (Passenger(t, f, participantId) is not { } p) return NotOnFlight();
            CheckIns.Mark(p, f, CheckInBy.Organizer, clock.GetUtcNow());
            await db.SaveChangesAsync();
            return Results.Ok(await db.Details(t));
        });

        flight.MapDelete("/{participantId:guid}", async (Guid tripId, Guid flightId, Guid participantId, Db db) =>
        {
            if (await Load(db, tripId, flightId) is not var (t, f)) return Validation.NotFound("lot");
            if (t.Participants.FirstOrDefault(x => x.Id == participantId) is not { } p) return Validation.NotFound("uczestnik");
            CheckIns.Undo(p, f);   // karta pokładowa usuwa się razem z odprawą (kaskada w bazie)
            await db.SaveChangesAsync();
            return Results.Ok(await db.Details(t));
        });

        flight.MapPut("/{participantId:guid}/pass", async (Guid tripId, Guid flightId, Guid participantId, HttpRequest req, Db db, TimeProvider clock) =>
        {
            if (await Load(db, tripId, flightId) is not var (t, f)) return Validation.NotFound("lot");
            if (Passenger(t, f, participantId) is not { } p) return NotOnFlight();
            if (await Upload(db, t, f, p, req, CheckInBy.Organizer, clock) is { } error) return error;
            return Results.Ok(await db.Details(t));
        }).DisableAntiforgery();

        flight.MapGet("/{participantId:guid}/pass", async (Guid tripId, Guid flightId, Guid participantId, Db db, HttpContext ctx) =>
        {
            if (await Load(db, tripId, flightId) is not var (t, f)) return Validation.NotFound("lot");
            if (t.Participants.FirstOrDefault(x => x.Id == participantId) is not { } p) return Validation.NotFound("uczestnik");
            return await Download(db, t, f, p, ctx);
        });

        flight.MapDelete("/{participantId:guid}/pass", async (Guid tripId, Guid flightId, Guid participantId, Db db) =>
        {
            if (await Load(db, tripId, flightId) is not var (t, f)) return Validation.NotFound("lot");
            if (t.Participants.FirstOrDefault(x => x.Id == participantId) is not { } p) return Validation.NotFound("uczestnik");
            await RemovePass(db, CheckIns.Of(p, f));
            await db.SaveChangesAsync();
            return Results.Ok(await db.Details(t));
        });

        // --- Uczestnik (panel, bez logowania): tylko własne odprawy i karty ---
        var panel = app.MapGroup("/api/panel/{token}/trips/{tripId:guid}/flights/{flightId:guid}");

        panel.MapPost("/check-in", async (string token, Guid tripId, Guid flightId, Db db, TimeProvider clock) =>
        {
            if (await Mine(db, token, tripId, flightId) is not var (person, t, f, me)) return PanelNotFound();
            if (CheckIns.State(f, db.Now) == CheckInState.NotYet)
                return Results.Problem(statusCode: 400, title: "Odprawa na ten lot jeszcze się nie otworzyła.");
            CheckIns.Mark(me, f, CheckInBy.Participant, clock.GetUtcNow());
            await db.SaveChangesAsync();
            return Results.Ok(await PanelEndpoints.Panel(db, person));
        }).AllowAnonymous();

        panel.MapDelete("/check-in", async (string token, Guid tripId, Guid flightId, Db db) =>
        {
            if (await Mine(db, token, tripId, flightId) is not var (person, _, f, me)) return PanelNotFound();
            CheckIns.Undo(me, f);
            await db.SaveChangesAsync();
            return Results.Ok(await PanelEndpoints.Panel(db, person));
        }).AllowAnonymous();

        panel.MapPut("/pass", async (string token, Guid tripId, Guid flightId, HttpRequest req, Db db, TimeProvider clock) =>
        {
            if (await Mine(db, token, tripId, flightId) is not var (person, t, f, me)) return PanelNotFound();
            if (await Upload(db, t, f, me, req, CheckInBy.Participant, clock) is { } error) return error;
            return Results.Ok(await PanelEndpoints.Panel(db, person));
        }).AllowAnonymous().DisableAntiforgery().RequireRateLimiting(UploadLimit);

        panel.MapGet("/pass", async (string token, Guid tripId, Guid flightId, Db db, HttpContext ctx) =>
        {
            if (await Mine(db, token, tripId, flightId) is not var (_, t, f, me)) return PanelNotFound();
            return await Download(db, t, f, me, ctx);
        }).AllowAnonymous();

        panel.MapDelete("/pass", async (string token, Guid tripId, Guid flightId, Db db) =>
        {
            if (await Mine(db, token, tripId, flightId) is not var (person, _, f, me)) return PanelNotFound();
            await RemovePass(db, CheckIns.Of(me, f));
            await db.SaveChangesAsync();
            return Results.Ok(await PanelEndpoints.Panel(db, person));
        }).AllowAnonymous();
    }

    static async Task<(Trip, Flight)?> Load(Db db, Guid tripId, Guid flightId) =>
        await db.LoadTrip(tripId) is { } t && t.Flights.FirstOrDefault(f => f.Id == flightId) is { } f ? (t, f) : null;

    static Participant? Passenger(Trip t, Flight f, Guid participantId) =>
        t.Participants.FirstOrDefault(p => p.Id == participantId && p.Flights.Any(x => x.Id == f.Id));

    /// <summary>Osoba z linku, jej wyjazd, lot i ona jako uczestnik – tylko gdy leci tym lotem.</summary>
    static async Task<(Person, Trip, Flight, Participant)?> Mine(Db db, string token, Guid tripId, Guid flightId)
    {
        if (await PanelEndpoints.Find(db, token) is not { } person) return null;
        if (await Load(db, tripId, flightId) is not var (t, f)) return null;
        var me = t.Participants.FirstOrDefault(p => p.PersonId == person.Id && p.Flights.Any(x => x.Id == f.Id));
        return me is null ? null : (person, t, f, me);
    }

    static IResult NotOnFlight() => Results.Problem(statusCode: 400, title: "Ta osoba nie leci tym lotem.");

    static IResult PanelNotFound() =>
        Results.Problem(statusCode: 404, title: "Nie znaleziono lotu albo link jest nieaktywny.");

    static async Task<IResult?> Upload(Db db, Trip t, Flight f, Participant p, HttpRequest req, CheckInBy by, TimeProvider clock)
    {
        if (CheckIns.Of(p, f) is not { } c)
            return Results.Problem(statusCode: 400, title: "Kartę pokładową można dodać dopiero po odprawie.");
        if (!CheckIns.CanUploadPass(t, c, db.Now))
            return Results.Problem(statusCode: 400, title: "Wyjazd się skończył – karty pokładowe są już usuwane.");
        if (req.ContentLength > BoardingPassFile.MaxBytes) return TooBig();
        using var ms = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await req.Body.ReadAsync(buffer)) > 0)
        {
            ms.Write(buffer, 0, read);
            if (ms.Length > BoardingPassFile.MaxBytes) return TooBig();
        }
        var data = ms.ToArray();
        if (BoardingPassFile.ContentType(data) is not { } type)
            return Results.Problem(statusCode: 400, title: "Karta pokładowa musi być plikiem PDF albo zdjęciem (JPG, PNG, WEBP).");

        var stored = await db.BoardingPasses.FindAsync(c.Id);
        if (stored is null) db.BoardingPasses.Add(new BoardingPassData { Id = c.Id, Data = data });
        else stored.Data = data;
        c.PassContentType = type;
        c.PassSize = data.Length;
        c.PassUploadedAt = clock.GetUtcNow();
        c.PassUploadedBy = by;
        await db.SaveChangesAsync();
        return null;
    }

    static IResult TooBig() => Results.Problem(statusCode: 400, title: "Plik jest za duży – najwyżej 5 MB.");

    static async Task<IResult> Download(Db db, Trip t, Flight f, Participant p, HttpContext ctx)
    {
        var c = CheckIns.Of(p, f);
        if (!CheckIns.PassAvailable(t, c, db.Now) || await db.BoardingPasses.AsNoTracking().FirstOrDefaultAsync(x => x.Id == c!.Id) is not { } file)
            return Results.Problem(statusCode: 404, title: "Brak karty pokładowej.");
        var type = c!.PassContentType ?? "application/octet-stream";
        var name = BoardingPassFile.FileName(f, p, type);
        ctx.Response.Headers.ContentDisposition = $"inline; filename=\"{name}\"";
        ctx.Response.Headers.CacheControl = "private, no-store";
        ctx.Response.Headers["Content-Security-Policy"] = "sandbox; default-src 'none'; img-src 'self'; style-src 'unsafe-inline'";
        return Results.Bytes(file.Data, type);
    }

    static async Task RemovePass(Db db, FlightCheckIn? c)
    {
        if (c is null) return;
        if (await db.BoardingPasses.FindAsync(c.Id) is { } file) db.BoardingPasses.Remove(file);
        c.PassContentType = null;
        c.PassSize = null;
        c.PassUploadedAt = null;
        c.PassUploadedBy = null;
    }

    /// <summary>Usuwa karty pokładowe, którym minął termin (36 h po powrocie). Zwraca liczbę usuniętych.</summary>
    public static async Task<int> CleanupPasses(Db db, CancellationToken ct = default)
    {
        var trips = await db.Trips.Include(t => t.Flights).Include(t => t.Hotels).Include(t => t.PlanItems)
            .Include(t => t.Participants).ThenInclude(p => p.CheckIns)
            .Where(t => t.Participants.Any(p => p.CheckIns.Any(c => c.PassSize != null)))
            .AsSplitQuery().ToListAsync(ct);
        var removed = 0;
        foreach (var t in trips)
        {
            if (CheckIns.PassesExpireAt(t) is not { } until || db.Now < until) continue;
            foreach (var c in t.Participants.SelectMany(p => p.CheckIns).Where(c => c.HasPass))
            {
                await RemovePass(db, c);
                removed++;
            }
        }
        await db.SaveChangesAsync(ct);
        return removed;
    }
}

/// <summary>Co godzinę (i zaraz po starcie) usuwa karty pokładowe 36 h po powrocie z wyjazdu.</summary>
public class BoardingPassCleanup(IServiceScopeFactory scopes, TimeProvider clock, ILogger<BoardingPassCleanup> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var n = await CheckInEndpoints.CleanupPasses(scope.ServiceProvider.GetRequiredService<Db>(), stop);
                if (n > 0) log.LogInformation("Usunięto karty pokładowe po powrocie z wyjazdu: {Count}.", n);
                var k = await TicketEndpoints.Cleanup(scope.ServiceProvider.GetRequiredService<Db>(), stop);
                if (k > 0) log.LogInformation("Usunięto bilety po powrocie z wyjazdu: {Count}.", k);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                log.LogWarning(e, "Nie udało się usunąć starych kart pokładowych.");
            }
            try { await Task.Delay(TimeSpan.FromHours(1), clock, stop); } catch (OperationCanceledException) { }
        }
    }
}
