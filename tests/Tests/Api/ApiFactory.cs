using Api.Data;
using Api.External;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Tests.Api;

/// <summary>
/// API na osobnej bazie <c>wyjazdy_tests</c> (ten sam kontener co w docker-compose).
/// Baza jest kasowana raz na przebieg testów i tworzona od nowa migracjami przy starcie API.
/// Każdy test zakłada własne dane, więc testy nie zależą od siebie.
/// Inny serwer: zmienna środowiskowa WYJAZDY_TEST_DB z pełnym connection stringiem.
/// </summary>
public class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public static readonly DateOnly Today = new(2027, 1, 10);

    public static readonly string ConnectionString =
        Environment.GetEnvironmentVariable("WYJAZDY_TEST_DB")
        ?? "Host=localhost;Database=wyjazdy_tests;Username=postgres;Password=dev";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Db", ConnectionString);
        builder.UseSetting("Nbp:DisableDailyRefresh", "true");
        builder.UseSetting("Limits:PerMinute", "1000000");
        builder.UseSetting("Limits:LoginPer15Min", "1000000");
        builder.UseSetting("Encryption:Key", Convert.ToBase64String(new byte[32].Select((_, i) => (byte)i).ToArray()));
        // Testy nigdy nie łączą się z prawdziwymi usługami zewnętrznymi.
        builder.ConfigureTestServices(s =>
        {
            s.AddSingleton<IFlightLookup, FakeFlightLookup>();
            s.AddSingleton<IPlaceSearch, FakePlaceSearch>();
            s.AddSingleton<IWikipedia, FakeWikipedia>();
            s.AddSingleton<IWeather, FakeWeather>();
            s.AddSingleton<IMapTiles, FakeMapTiles>();
            s.AddSingleton<INbpRates, FakeNbpRates>();
            // Stała „dzisiejsza” data – terminy płatności nie zależą od dnia uruchomienia testów.
            s.AddSingleton<TimeProvider>(new FixedClock(Today));
        });
    }

    public async Task InitializeAsync()
    {
        await using var db = new Db(new DbContextOptionsBuilder<Db>().UseNpgsql(ConnectionString).Options);
        await db.Database.EnsureDeletedAsync();
        _ = Server; // start API => Database.Migrate()
    }

    public const string Email = "organizator@test.pl";
    public const string Password = "testowe-haslo-123";
    static readonly SemaphoreSlim Gate = new(1, 1);
    string? session;

    /// <summary>Każdy klient testów wysyła ciasteczko sesji organizatora (konto zakładane przy pierwszym logowaniu).</summary>
    protected override void ConfigureClient(HttpClient client)
    {
        base.ConfigureClient(client);
        client.DefaultRequestHeaders.Add("Cookie", Session());
    }

    string Session()
    {
        Gate.Wait();
        try { return session ??= LogIn(Server.CreateClient()).GetAwaiter().GetResult(); }
        finally { Gate.Release(); }
    }

    /// <summary>Po zmianie hasła stare sesje przestają działać – kolejni klienci logują się od nowa.</summary>
    public void ResetSession() => session = null;

    static async Task<string> LogIn(HttpClient raw)
    {
        var s = await raw.PostAsJsonAsync("/api/auth/setup", new { email = Email, password = Password });
        if (!s.IsSuccessStatusCode && (int)s.StatusCode != 409) throw new InvalidOperationException($"Setup: {s.StatusCode}");
        var r = await raw.PostAsJsonAsync("/api/auth/login", new { email = Email, password = Password });
        r.EnsureSuccessStatusCode();
        return string.Join("; ", r.Headers.GetValues("Set-Cookie").Select(c => c.Split(';')[0]));
    }

    /// <summary>Klient bez zalogowania.</summary>
    public HttpClient CreateAnonymousClient() => Server.CreateClient();

    /// <summary>Klient jak przeglądarka: zapamiętuje ciasteczka, zalogowany od nowa (do testów wylogowania i zmiany hasła).</summary>
    public async Task<HttpClient> CreateBrowserClient()
    {
        var c = new HttpClient(new CookieContainerHandler { InnerHandler = Server.CreateHandler() }) { BaseAddress = new Uri("http://localhost") };
        (await c.PostAsJsonAsync("/api/auth/login", new { email = Email, password = Password })).EnsureSuccessStatusCode();
        return c;
    }

    public Db CreateDb() => Services.CreateScope().ServiceProvider.GetRequiredService<Db>();

    Task IAsyncLifetime.DisposeAsync() => base.DisposeAsync().AsTask();
}

[CollectionDefinition("api")]
public class ApiCollection : ICollectionFixture<ApiFactory>;
