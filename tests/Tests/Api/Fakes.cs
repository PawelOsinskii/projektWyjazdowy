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

/// <summary>Podróbka Google Places: „Alpenhof” – jedno miejsce ze zdjęciem; „brak” – nic.</summary>
public class FakePlaceSearch : IPlaceSearch
{
    public const string PlaceId = "ChIJ_alpenhof_123";
    public static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xD9];

    public Task<IReadOnlyList<PlaceInfo>> Search(string query, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<PlaceInfo>>(query.Contains("Alpenhof")
            ? [new(PlaceId, "Hotel Alpenhof", "Dorfstraße 1, 5700 Zell am See, Austria", "Zell am See", "https://maps.google.com/?cid=1", true)]
            : []);

    public Task<PlacePhoto?> Photo(string placeId, CancellationToken ct = default) =>
        Task.FromResult(placeId == PlaceId ? new PlacePhoto(Jpeg, "image/jpeg") : null);
}
