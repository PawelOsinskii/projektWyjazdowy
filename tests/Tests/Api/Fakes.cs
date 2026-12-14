using Api.External;

namespace Tests.Api;

/// <summary>Podróbka AeroDataBox: „LO351” – lot z Warszawy, „LO3904” – z Gdańska, „XX500” – awaria, „XX503” – brak klucza.</summary>
public class FakeFlightLookup : IFlightLookup
{
    public Task<IReadOnlyList<FlightInfo>> Find(string number, DateOnly date, CancellationToken ct = default) =>
        number.Replace(" ", "") switch
        {
            "LO351" => Task.FromResult<IReadOnlyList<FlightInfo>>(
                [new("LO 351", "LOT", "WAW", "Warszawa", "SZG", "Salzburg", date, new(9, 40), null, new(11, 25))]),
            "LO3904" => Task.FromResult<IReadOnlyList<FlightInfo>>(
                [new("LO 3904", "LOT", "GDN", "Gdańsk", "WAW", "Warszawa", date, new(6, 10), null, new(7, 5))]),
            "XX500" => throw new ExternalServiceException("Serwis z danymi lotów nie odpowiada."),
            "XX503" => throw new ExternalServiceException("Brak klucza AeroDataBox.", notConfigured: true),
            _ => Task.FromResult<IReadOnlyList<FlightInfo>>([]),
        };
}

/// <summary>Podróbka Geoapify: „Alpenhof” – jedno miejsce; „limit” – wyczerpany limit; inne – nic.</summary>
public class FakePlaceSearch : IPlaceSearch
{
    public Task<IReadOnlyList<PlaceInfo>> Search(string query, CancellationToken ct = default) =>
        query.Contains("limit")
            ? throw new ExternalServiceException("Wyczerpany dzienny limit Geoapify.")
            : Task.FromResult<IReadOnlyList<PlaceInfo>>(query.Contains("Alpenhof")
                ? [new("Hotel Alpenhof", "Dorfstraße 1, 5700 Zell am See, Austria", "Zell am See", 47.3239512, 12.7962501)]
                : []);

    /// <summary>Liczba zapytań „w pobliżu” (sprawdzenie pamięci podręcznej).</summary>
    public int NearbyCalls;

    /// <summary>Okolice Areny w Weronie; szerokość −89 symuluje wyczerpany limit.</summary>
    public Task<IReadOnlyList<Domain.NearbyPlace>> Nearby(double latitude, double longitude, int radiusMeters,
        IReadOnlyCollection<string> categories, CancellationToken ct = default)
    {
        Interlocked.Increment(ref NearbyCalls);
        if (latitude < -88) throw new ExternalServiceException("Wyczerpany dzienny limit Geoapify.");
        return Task.FromResult<IReadOnlyList<Domain.NearbyPlace>>([
            new("Castel San Pietro", "Via Fontana del Ferro, Werona", 45.4475, 11.0005, ["tourism.attraction.viewpoint"]),
            new("Arena di Verona", "Via Anfiteatro, 37121 Werona", 45.439021, 10.9949316, ["tourism.sights.archaeological_site"],
                "https://www.arena.it", "Tu-Su 09:00-19:00", "Q641556", "it:Arena di Verona"),
            new("Stadio Marcantonio Bentegodi", "Piazzale Olimpia, Werona", 45.4353, 10.9686, ["sport.stadium"],
                Wikipedia: "it:Stadio Marcantonio Bentegodi"),
        ]);
    }
}

/// <summary>Wikipedia: Arena ma polski artykuł i opis; reszta – brak.</summary>
public class FakeWikipedia : IWikipedia
{
    public int EntityCalls;

    public Task<IReadOnlyDictionary<string, (string? Description, IReadOnlyDictionary<string, string> Sitelinks)>> Entities(
        IReadOnlyCollection<string> ids, CancellationToken ct = default)
    {
        Interlocked.Increment(ref EntityCalls);
        var r = new Dictionary<string, (string?, IReadOnlyDictionary<string, string>)>();
        if (ids.Contains("Q641556")) r["Q641556"] = ("amfiteatr rzymski w Weronie", new Dictionary<string, string> { ["pl"] = "Arena w Weronie" });
        return Task.FromResult<IReadOnlyDictionary<string, (string? Description, IReadOnlyDictionary<string, string> Sitelinks)>>(r);
    }

    public Task<WikiSummary?> Summary(Domain.WikiArticle a, CancellationToken ct = default) =>
        Task.FromResult(a.Title == "Arena w Weronie"
            ? new WikiSummary("Arena w Weronie", "Rzymski amfiteatr z I wieku.", "https://upload.wikimedia.org/x.jpg", a.Url)
            : null);
}

/// <summary>Zegar z ustaloną datą (południe czasu lokalnego).</summary>
public class FixedClock(DateOnly today) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() =>
        new DateTimeOffset(today.ToDateTime(new TimeOnly(12, 0)), TimeZoneInfo.Local.GetUtcOffset(today.ToDateTime(new TimeOnly(12, 0)))).ToUniversalTime();
}

public class FakeMapTiles : IMapTiles
{
    public static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47];
    public Task<byte[]> Tile(int z, int x, int y, CancellationToken ct = default) =>
        z == 19 ? throw new ExternalServiceException("Wyczerpany dzienny limit map Geoapify.") : Task.FromResult(Png);
}

/// <summary>Kursy NBP: EUR 4,30, DKK 0,5712, USD 4,0185; CLP – serwer NBP nie odpowiada.</summary>
public class FakeNbpRates : INbpRates
{
    public static readonly DateOnly TableDate = new(2027, 1, 8);
    public int Calls;

    public Task<NbpRate> Mid(string code, CancellationToken ct = default)
    {
        Interlocked.Increment(ref Calls);
        return code switch
        {
            "EUR" => Task.FromResult(new NbpRate("EUR", 4.30m, TableDate)),
            "DKK" => Task.FromResult(new NbpRate("DKK", 0.5712m, TableDate)),
            "USD" => Task.FromResult(new NbpRate("USD", 4.0185m, TableDate)),
            _ => throw new ExternalServiceException("Serwer NBP nie odpowiada – wpisz kurs ręcznie."),
        };
    }
}

/// <summary>Pogoda bez internetu: archiwum – 2 lata po 2 dni, prognoza – słońce, licznik zapytań.</summary>
public class FakeWeather : global::Api.External.IWeather
{
    public int Calls;
    public Task<IReadOnlyList<Domain.DailyWeather>?> Archive(double lat, double lon, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        Calls++;
        var y = to.Year;
        IReadOnlyList<Domain.DailyWeather> days = [new(new(y, to.Month, to.Day), 30, 18, 0), new(new(y - 1, to.Month, to.Day), 26, 14, 3)];
        return Task.FromResult<IReadOnlyList<Domain.DailyWeather>?>(days);
    }

    public Task<IReadOnlyList<Domain.DailyWeather>?> Forecast(double lat, double lon, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        Calls++;
        IReadOnlyList<Domain.DailyWeather> days = [new(from, 24.4, 12.6, null, 0, 10)];
        return Task.FromResult<IReadOnlyList<Domain.DailyWeather>?>(days);
    }
}
