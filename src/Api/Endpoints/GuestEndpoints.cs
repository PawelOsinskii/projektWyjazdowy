using Api.Data;
using Domain;
using Microsoft.EntityFrameworkCore;

namespace Api.Endpoints;

/// <summary>Strona gościa: jeden wspólny link (np. na grupę WhatsApp) z listą wyjazdów, ceną dla gości i „zapisanych 8/20”.</summary>
public static class GuestEndpoints
{
    public static void MapGuestEndpoints(this WebApplication app)
    {
        // --- Organizator: link gościa (powstaje przy pierwszym pobraniu, „Nowy link” unieważnia stary) ---
        app.MapGet("/api/guest-link", async (Db db) =>
        {
            var o = await Profile(db);
            if (o.GuestTokenHash is null || o.GuestToken.Length == 0) { Renew(o); await db.SaveChangesAsync(); }
            return Results.Ok(new LinkDto(o.GuestToken));
        });

        app.MapPost("/api/guest-link", async (Db db) =>
        {
            var o = await Profile(db);
            var token = Renew(o);
            await db.SaveChangesAsync();
            return Results.Ok(new LinkDto(token));
        });

        // --- Gość (bez logowania) ---
        app.MapGet("/api/guest/{token}", async (string token, Db db) =>
        {
            if (await Find(db, token) is not { } o) return Inactive();
            var trips = await db.Trips.AsNoTracking().Include(t => t.Participants).Include(t => t.Hotels)
                .Where(t => t.Organized && t.ShowToGuests).ToListAsync();
            return Results.Ok(new GuestDto(PanelMap.Organizer(o), Guests.Trips(trips, db.Today).Select(GuestTripDto.From)));
        }).AllowAnonymous();

        // Strona jednego wyjazdu (link „Udostępnij”): co w cenie, warunki zapisu, program dni – nigdy imion, lotów ani kosztów.
        app.MapGet("/api/guest/{token}/trips/{tripId:guid}", async (string token, Guid tripId, Db db) =>
        {
            if (await Find(db, token) is null) return Inactive();
            return await Visible(db, tripId) is { } g ? Results.Ok(GuestTripDetailsDto.From(g)) : NoTrip();
        }).AllowAnonymous();

        app.MapGet("/api/guest/{token}/trips/{tripId:guid}/weather",
            async (string token, Guid tripId, Db db, Api.External.IWeather weather, Microsoft.Extensions.Caching.Memory.IMemoryCache cache) =>
        {
            if (await Find(db, token) is null) return Inactive();
            return await Visible(db, tripId) is { } g ? Results.Ok(await WeatherEndpoints.For(g.Trip, db.Today, weather, cache)) : NoTrip();
        }).AllowAnonymous();

        // Panel uczestnika: „Inne wyjazdy” – ta sama strona wyjazdu co dla gościa.
        app.MapGet("/api/panel/{token}/other/{tripId:guid}", async (string token, Guid tripId, Db db) =>
        {
            if (await PanelEndpoints.Find(db, token) is null) return Inactive();
            return await Visible(db, tripId) is { } g ? Results.Ok(GuestTripDetailsDto.From(g)) : NoTrip();
        }).AllowAnonymous();
    }

    static async Task<OrganizerProfile?> Find(Db db, string token)
    {
        if (token.Length is < 20 or > 64) return null;
        var hash = PanelEndpoints.Hash(token);
        return await db.Organizer.AsNoTracking().FirstOrDefaultAsync(o => o.GuestTokenHash == hash);
    }

    /// <summary>Wyjazd widoczny dla gości (organizowany, „Pokaż gościom”, nie przeszły) albo null.</summary>
    internal static async Task<GuestTrip?> Visible(Db db, Guid tripId)
    {
        var t = await db.Trips.AsNoTracking().Include(x => x.Participants).Include(x => x.Hotels).Include(x => x.PlanItems)
            .FirstOrDefaultAsync(x => x.Id == tripId && x.Organized && x.ShowToGuests);
        return t is null ? null : Guests.Trips([t], db.Today).SingleOrDefault();
    }

    static IResult NoTrip() => Results.Problem(statusCode: 404, title: "Ten wyjazd nie jest już dostępny.");

    static async Task<OrganizerProfile> Profile(Db db)
    {
        var o = await db.Organizer.FindAsync(OrganizerProfile.SingleId);
        if (o is null) db.Organizer.Add(o = new OrganizerProfile());
        return o;
    }

    static string Renew(OrganizerProfile o)
    {
        var token = PanelEndpoints.NewToken();
        o.GuestToken = token;
        o.GuestTokenHash = PanelEndpoints.Hash(token);
        return token;
    }

    static IResult Inactive() =>
        Results.Problem(statusCode: 404, title: "Ten link jest nieaktywny. Poproś organizatora o nowy link.");
}
