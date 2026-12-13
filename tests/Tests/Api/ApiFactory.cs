using Api.Data;
using Api.External;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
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
        builder.UseSetting("Encryption:Key", Convert.ToBase64String(new byte[32].Select((_, i) => (byte)i).ToArray()));
        // Testy nigdy nie łączą się z prawdziwymi usługami zewnętrznymi.
        builder.ConfigureTestServices(s =>
        {
            s.AddSingleton<IFlightLookup, FakeFlightLookup>();
            s.AddSingleton<IPlaceSearch, FakePlaceSearch>();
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

    public Db CreateDb() => Services.CreateScope().ServiceProvider.GetRequiredService<Db>();

    Task IAsyncLifetime.DisposeAsync() => base.DisposeAsync().AsTask();
}

[CollectionDefinition("api")]
public class ApiCollection : ICollectionFixture<ApiFactory>;
