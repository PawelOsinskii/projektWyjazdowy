using System.Net;
using System.Security.Claims;
using Api.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Api.Endpoints;

public record LoginInput(string? Email, string? Password, string? SetupCode = null);
public record PasswordChangeInput(string? Current, string? New);
public record MeDto(bool LoggedIn, string? Email, bool SetupNeeded);

/// <summary>
/// Logowanie organizatora: ciasteczko sesji (90 dni, przedłużane), hasło jako skrót PBKDF2.
/// Pierwsze konto można założyć tylko z tego komputera (localhost) albo z kodem „Auth:SetupCode” (sekret w chmurze),
/// i tylko gdy w bazie nie ma jeszcze żadnego konta.
/// </summary>
public static class AuthEndpoints
{
    public const string LoginLimit = "login";
    public const string StampClaim = "stamp";
    public const int MinPassword = 10;
    static readonly PasswordHasher<Account> Hasher = new();

    public static void MapAuthEndpoints(this WebApplication app)
    {
        var g = app.MapGroup("/api/auth").AllowAnonymous();

        g.MapGet("/me", async (HttpContext http, Db db) =>
            Results.Ok(new MeDto(http.User.Identity?.IsAuthenticated == true, http.User.FindFirstValue(ClaimTypes.Email),
                !await db.Accounts.AnyAsync())));

        g.MapPost("/setup", async (LoginInput input, HttpContext http, Db db, TimeProvider clock, IConfiguration config) =>
        {
            if (await db.Accounts.AnyAsync()) return Results.Problem(statusCode: 409, title: "Konto organizatora już istnieje – zaloguj się.");
            var code = config["Auth:SetupCode"];
            var codeOk = code is { Length: >= 16 } && input.SetupCode is not null
                && System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                    System.Text.Encoding.UTF8.GetBytes(code), System.Text.Encoding.UTF8.GetBytes(input.SetupCode));
            if (!IsLocal(http) && !codeOk) return Results.Problem(statusCode: 403, title: "Pierwsze konto można założyć tylko na komputerze, na którym działa aplikacja.");
            var v = ValidateNew(input.Email, input.Password, "password");
            if (!v.IsValid) return v.Problem();
            var a = new Account { Email = Normalize(input.Email!), CreatedAt = clock.GetUtcNow() };
            a.PasswordHash = Hasher.HashPassword(a, input.Password!);
            db.Accounts.Add(a);
            await db.SaveChangesAsync();
            await SignIn(http, a);
            return Results.Ok(new MeDto(true, a.Email, false));
        }).RequireRateLimiting(LoginLimit);

        g.MapPost("/login", async (LoginInput input, HttpContext http, Db db) =>
        {
            var email = Normalize(input.Email ?? "");
            var a = await db.Accounts.FirstOrDefaultAsync(x => x.Email == email);
            var ok = a is not null && input.Password is { Length: > 0 }
                && Hasher.VerifyHashedPassword(a, a.PasswordHash, input.Password) != PasswordVerificationResult.Failed;
            if (!ok) return Results.Problem(statusCode: 401, title: "Nieprawidłowy e-mail lub hasło.");
            if (Hasher.VerifyHashedPassword(a!, a!.PasswordHash, input.Password!) == PasswordVerificationResult.SuccessRehashNeeded)
            {
                a.PasswordHash = Hasher.HashPassword(a, input.Password!);
                await db.SaveChangesAsync();
            }
            await SignIn(http, a);
            return Results.Ok(new MeDto(true, a.Email, false));
        }).RequireRateLimiting(LoginLimit);

        g.MapPost("/logout", async (HttpContext http) =>
        {
            await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.NoContent();
        });

        // Zmiana hasła (zalogowany): wylogowuje inne urządzenia.
        app.MapPost("/api/auth/password", async (PasswordChangeInput input, HttpContext http, Db db) =>
        {
            var a = await Current(http.User, db);
            if (a is null) return Results.Unauthorized();
            if (input.Current is null || Hasher.VerifyHashedPassword(a, a.PasswordHash, input.Current) == PasswordVerificationResult.Failed)
                return new Validation().Error("current", "Obecne hasło jest nieprawidłowe.").Problem();
            var v = ValidateNew(a.Email, input.New, "new");
            if (!v.IsValid) return v.Problem();
            a.PasswordHash = Hasher.HashPassword(a, input.New!);
            a.SessionStamp = Guid.NewGuid().ToString("N");
            await db.SaveChangesAsync();
            await SignIn(http, a);
            return Results.NoContent();
        }).RequireRateLimiting(LoginLimit);
    }

    static string Normalize(string email) => email.Trim().ToLowerInvariant();

    static Validation ValidateNew(string? email, string? password, string passwordField)
    {
        var v = new Validation();
        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@') || email.Trim().Length > 200) v.Error("email", "Podaj poprawny adres e-mail.");
        if (password is null || password.Length < MinPassword) v.Error(passwordField, $"Hasło musi mieć co najmniej {MinPassword} znaków.");
        else if (password.Length > 200) v.Error(passwordField, "Hasło może mieć najwyżej 200 znaków.");
        return v;
    }

    /// <summary>Zapytanie z tego komputera (bez pośrednika z internetu). W testach adres jest pusty.</summary>
    static bool IsLocal(HttpContext http) => http.Connection.RemoteIpAddress is not { } ip || IPAddress.IsLoopback(ip);

    static async Task<Account?> Current(ClaimsPrincipal? user, Db db) =>
        Guid.TryParse(user?.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? await db.Accounts.FindAsync(id) : null;

    static Task SignIn(HttpContext http, Account a) =>
        http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, a.Id.ToString()), new Claim(ClaimTypes.Email, a.Email), new Claim(StampClaim, a.SessionStamp)],
                CookieAuthenticationDefaults.AuthenticationScheme)),
            new AuthenticationProperties { IsPersistent = true });

    /// <summary>Sesja jest ważna, dopóki konto istnieje i hasło się nie zmieniło (jedno zapytanie po kluczu na żądanie).</summary>
    public static async Task ValidateSession(CookieValidatePrincipalContext ctx)
    {
        var db = ctx.HttpContext.RequestServices.GetRequiredService<Db>();
        var a = await Current(ctx.Principal, db);
        if (a is null || a.SessionStamp != ctx.Principal?.FindFirstValue(StampClaim))
        {
            ctx.RejectPrincipal();
            await ctx.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        }
    }
}
