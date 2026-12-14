using System.Security.Cryptography;
using System.Text;
using Api.Data;
using Domain;
using Microsoft.EntityFrameworkCore;

namespace Api.Endpoints;

/// <summary>Osobisty link uczestnika (panel), wiadomości do organizatora i kontakt organizatora.</summary>
public static class PanelEndpoints
{
    /// <summary>Kod linku: 24 losowe bajty (base64url, 32 znaki) – nie do odgadnięcia.</summary>
    internal static string NewToken() => Base64Url(RandomNumberGenerator.GetBytes(24));

    internal static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    static string Base64Url(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>Nadaje osobie nowy kod linku (stary przestaje działać).</summary>
    internal static string Renew(Person p)
    {
        var token = NewToken();
        p.AccessToken = token;
        p.AccessTokenHash = Hash(token);
        return token;
    }

    public static void MapPanelEndpoints(this WebApplication app)
    {
        // --- Organizator: link osoby ---
        app.MapGet("/api/people/{id:guid}/link", async (Guid id, Db db) =>
        {
            if (await db.People.FindAsync(id) is not { } p) return Validation.NotFound("osoba");
            if (p.AccessTokenHash is null || p.AccessToken.Length == 0) { Renew(p); await db.SaveChangesAsync(); }
            return Results.Ok(new LinkDto(p.AccessToken));
        });

        app.MapPost("/api/people/{id:guid}/link", async (Guid id, Db db) =>
        {
            if (await db.People.FindAsync(id) is not { } p) return Validation.NotFound("osoba");
            var token = Renew(p);
            await db.SaveChangesAsync();
            return Results.Ok(new LinkDto(token));
        });

        // --- Organizator: kontakt i wiadomości ---
        app.MapGet("/api/organizer", async (Db db) => Results.Ok(PanelMap.Organizer(await db.Organizer.FindAsync(OrganizerProfile.SingleId))));

        app.MapPut("/api/organizer", async (OrganizerInput n, Db db) =>
        {
            var v = new Validation();
            if (n.Name?.Trim().Length > 100) v.Error("name", "Najwyżej 100 znaków.");
            if (n.Phone?.Trim().Length > 30) v.Error("phone", "Najwyżej 30 znaków.");
            else if (n.Phone is { Length: > 0 } ph && OrganizerProfile.WhatsAppNumber(ph).Length is < 8 or > 15)
                v.Error("phone", "Podaj numer telefonu, np. +48 600 100 200.");
            if (!v.IsValid) return v.Problem();
            var o = await db.Organizer.FindAsync(OrganizerProfile.SingleId);
            if (o is null) db.Organizer.Add(o = new OrganizerProfile());
            o.Name = n.Name?.Trim() ?? "";
            o.Phone = n.Phone?.Trim() ?? "";
            await db.SaveChangesAsync();
            return Results.Ok(PanelMap.Organizer(o));
        });

        app.MapGet("/api/messages", async (Db db) => Results.Ok(await MessageList(db)));

        app.MapPost("/api/messages/{id:guid}/read", async (Guid id, Db db) =>
        {
            if (await db.Messages.FindAsync(id) is not { } m) return Validation.NotFound("wiadomość");
            m.ReadAt ??= DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
            return Results.Ok(await MessageList(db));
        });

        app.MapDelete("/api/messages/{id:guid}", async (Guid id, Db db) =>
        {
            if (await db.Messages.FindAsync(id) is not { } m) return Validation.NotFound("wiadomość");
            db.Messages.Remove(m);
            await db.SaveChangesAsync();
            return Results.Ok(await MessageList(db));
        });

        // --- Uczestnik (bez logowania, po kodzie z linku) ---
        app.MapGet("/api/panel/{token}", async (string token, Db db) =>
        {
            if (await Find(db, token) is not { } person) return LinkInactive();
            return Results.Ok(await Panel(db, person));
        }).AllowAnonymous();   // panel uczestnika – wejście z osobistego linku, bez logowania

        // Kalendarz uczestnika (.ics): jego nadchodzące wyjazdy – działa też jako subskrypcja (webcal://), więc telefon sam pobiera zmiany.
        app.MapGet("/api/panel/{token}/calendar.ics", async (string token, Db db, TimeProvider clock) =>
        {
            if (await Find(db, token) is not { } person) return LinkInactive();
            var trips = await db.Trips.AsNoTracking().WithEverything()
                .Where(t => t.Participants.Any(p => p.PersonId == person.Id)).ToListAsync();
            var events = ParticipantPanel.Trips(person, trips, db.Today, db.Now)
                .Where(x => x.Period.Status != TripStatus.Past).SelectMany(TripCalendar.ForParticipant);
            return Ics(TripCalendar.Ics("Moje wyjazdy", events, clock.GetUtcNow().UtcDateTime), "moje-wyjazdy.ics");
        }).AllowAnonymous();   // panel uczestnika – wejście z osobistego linku, bez logowania

        app.MapPost("/api/panel/{token}/messages", async (string token, PanelMessageInput n, Db db, TimeProvider clock) =>
        {
            if (await Find(db, token) is not { } person) return LinkInactive();
            var v = new Validation().Required("text", n.Text, 1000, "Wiadomość");
            if (n.TripId is { } tripId && !await db.Trips.AnyAsync(t => t.Id == tripId && t.Participants.Any(p => p.PersonId == person.Id)))
                v.Error("tripId", "Nie znaleziono wyjazdu.");
            // Ochrona przed zalaniem wiadomościami (np. link trafił do obcej osoby).
            var since = clock.GetUtcNow().AddDays(-1);
            if (await db.Messages.CountAsync(m => m.PersonId == person.Id && m.CreatedAt > since) >= 20)
                v.Error("text", "Wysłano już dużo wiadomości – spróbuj jutro albo napisz na WhatsAppie.");
            if (!v.IsValid) return v.Problem();
            db.Messages.Add(new ParticipantMessage { PersonId = person.Id, TripId = n.TripId, Text = n.Text!.Trim(), CreatedAt = clock.GetUtcNow() });
            await db.SaveChangesAsync();
            return Results.Ok();
        }).AllowAnonymous();   // panel uczestnika – wejście z osobistego linku, bez logowania
    }

    internal static async Task<Person?> Find(Db db, string token)
    {
        if (token.Length is < 20 or > 64) return null;
        var hash = Hash(token);
        return await db.People.FirstOrDefaultAsync(p => p.AccessTokenHash == hash);
    }

    /// <summary>Cały panel osoby (po każdej zmianie z panelu – odprawa, karta – wraca świeży stan).</summary>
    internal static async Task<PanelDto> Panel(Db db, Person person)
    {
        var trips = await db.Trips.AsNoTracking().WithEverything()
            .Where(t => t.Participants.Any(p => p.PersonId == person.Id)).ToListAsync();
        var list = ParticipantPanel.Trips(person, trips, db.Today, db.Now);
        // Inne wyjazdy: te same, co widzi gość – bez tych, na które osoba jest zapisana.
        var visible = await db.Trips.AsNoTracking().Include(t => t.Participants).Include(t => t.Hotels)
            .Where(t => t.Organized && t.ShowToGuests && !t.Participants.Any(p => p.PersonId == person.Id)).ToListAsync();
        return PanelMap.From(person, list, await db.Organizer.FindAsync(OrganizerProfile.SingleId), db.Today, Guests.Trips(visible, db.Today), db.Now);
    }

    internal static IResult Ics(string ics, string fileName) =>
        Results.File(System.Text.Encoding.UTF8.GetBytes(ics), "text/calendar; charset=utf-8", fileName);

    static IResult LinkInactive() =>
        Results.Problem(statusCode: 404, title: "Ten link jest nieaktywny. Poproś organizatora o nowy link.");

    static async Task<List<MessageItemDto>> MessageList(Db db)
    {
        var messages = await db.Messages.AsNoTracking().Include(m => m.Person).OrderByDescending(m => m.CreatedAt).Take(200).ToListAsync();
        var tripIds = messages.Where(m => m.TripId is not null).Select(m => m.TripId!.Value).Distinct().ToList();
        var names = await db.Trips.Where(t => tripIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => t.Name);
        return messages.Select(m => new MessageItemDto(m.Id, m.PersonId, m.Person?.FullName ?? "", m.TripId,
            m.TripId is { } id ? names.GetValueOrDefault(id) : null, m.Text, m.CreatedAt, m.ReadAt is not null)).ToList();
    }
}
