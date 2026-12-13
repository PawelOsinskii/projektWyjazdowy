using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Xunit;

namespace Tests.Api;

[Collection("api")]
public class AuthApiTests(ApiFactory api)
{
    [Fact]
    public async Task Without_login_only_panel_map_and_auth_are_available()
    {
        _ = api.CreateClient();
        var anon = api.CreateAnonymousClient();
        foreach (var url in new[] { "/api/trips", "/api/people", "/api/messages", "/api/organizer", "/api/cost-categories" })
            Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.PostAsJsonAsync("/api/trips", new { name = "X" })).StatusCode);

        var me = await anon.GetFromJsonAsync<Me>("/api/auth/me");
        Assert.False(me!.LoggedIn);
        Assert.False(me.SetupNeeded);
        // panel uczestnika: nieznany link → 404 (a nie 401) – dostępny bez logowania
        Assert.Equal(HttpStatusCode.NotFound, (await anon.GetAsync("/api/panel/" + new string('a', 32))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anon.GetAsync("/api/tiles/1/0/0.png")).StatusCode);
    }

    [Fact]
    public async Task Login_with_wrong_password_fails_and_logged_in_client_sees_trips()
    {
        var anon = api.CreateAnonymousClient();
        var bad = await anon.PostAsJsonAsync("/api/auth/login", new { email = ApiFactory.Email, password = "zle-haslo-123" });
        Assert.Equal(HttpStatusCode.Unauthorized, bad.StatusCode);
        Assert.Contains("Nieprawidłowy", await bad.Content.ReadAsStringAsync());

        var c = await api.CreateBrowserClient();
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/api/trips")).StatusCode);
        var me = await c.GetFromJsonAsync<Me>("/api/auth/me");
        Assert.True(me!.LoggedIn);
        Assert.Equal(ApiFactory.Email, me.Email);

        Assert.Equal(HttpStatusCode.NoContent, (await c.PostAsync("/api/auth/logout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync("/api/trips")).StatusCode);
    }

    [Fact]
    public async Task Second_account_cannot_be_created()
    {
        _ = api.CreateClient();   // konto organizatora testów już istnieje
        var r = await api.CreateAnonymousClient().PostAsJsonAsync("/api/auth/setup", new { email = "obcy@x.pl", password = "jakies-haslo-123" });
        Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
    }

    [Fact]
    public async Task Too_many_login_attempts_are_blocked()
    {
        using var limited = api.WithWebHostBuilder(b => b.UseSetting("Limits:LoginPer15Min", "3"));
        var anon = limited.Server.CreateClient();
        var codes = new List<HttpStatusCode>();
        for (var i = 0; i < 5; i++)
            codes.Add((await anon.PostAsJsonAsync("/api/auth/login", new { email = "x@x.pl", password = "zle-haslo-123" })).StatusCode);
        Assert.Contains(HttpStatusCode.TooManyRequests, codes);
    }

    [Fact]
    public async Task Password_change_requires_current_password_and_signs_out_other_devices()
    {
        var phone = await api.CreateBrowserClient();
        var laptop = await api.CreateBrowserClient();
        var wrong = await laptop.PostAsJsonAsync("/api/auth/password", new { current = "zle", @new = "nowe-haslo-12345" });
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        var tooShort = await laptop.PostAsJsonAsync("/api/auth/password", new { current = ApiFactory.Password, @new = "krotkie" });
        Assert.Equal(HttpStatusCode.BadRequest, tooShort.StatusCode);

        try
        {
            Assert.Equal(HttpStatusCode.NoContent,
                (await laptop.PostAsJsonAsync("/api/auth/password", new { current = ApiFactory.Password, @new = "nowe-haslo-12345" })).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await laptop.GetAsync("/api/trips")).StatusCode);
            // logowanie starym hasłem już nie działa
            var old = await api.CreateAnonymousClient().PostAsJsonAsync("/api/auth/login", new { email = ApiFactory.Email, password = ApiFactory.Password });
            Assert.Equal(HttpStatusCode.Unauthorized, old.StatusCode);
        }
        finally
        {
            // przywrócenie hasła dla pozostałych testów
            Assert.Equal(HttpStatusCode.NoContent,
                (await laptop.PostAsJsonAsync("/api/auth/password", new { current = "nowe-haslo-12345", @new = ApiFactory.Password })).StatusCode);
            api.ResetSession();
        }
        // inne urządzenie zalogowane przed zmianą hasła traci sesję
        Assert.Equal(HttpStatusCode.Unauthorized, (await phone.GetAsync("/api/trips")).StatusCode);
    }

    [Fact]
    public async Task Setup_code_is_needed_from_outside_and_only_while_no_account_exists()
    {
        _ = api.CreateClient();
        using var withCode = api.WithWebHostBuilder(b => b.UseSetting("Auth:SetupCode", "kod-zakladania-konta-123"));
        var r = await withCode.Server.CreateClient().PostAsJsonAsync("/api/auth/setup",
            new { email = "drugi@x.pl", password = "jakies-haslo-123", setupCode = "kod-zakladania-konta-123" });
        Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);   // konto już jest – kod nic nie daje
    }

    record Me(bool LoggedIn, string? Email, bool SetupNeeded);
}
