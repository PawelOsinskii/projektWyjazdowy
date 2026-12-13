using System.Net;
using Microsoft.Extensions.Options;

namespace Api.External;

/// <summary>Kafelki mapy (PNG). Klucz zostaje na serwerze – przeglądarka pobiera kafelki przez API.</summary>
public interface IMapTiles
{
    Task<byte[]> Tile(int z, int x, int y, CancellationToken ct = default);
}

/// <summary>Kafelki Geoapify (styl osm-bright, dane OpenStreetMap), ten sam darmowy klucz co wyszukiwanie.</summary>
public class GeoapifyMapTiles(HttpClient http, IOptions<GeoapifyOptions> options) : IMapTiles
{
    public async Task<byte[]> Tile(int z, int x, int y, CancellationToken ct = default)
    {
        var key = options.Value.ApiKey;
        if (string.IsNullOrWhiteSpace(key))
            throw new ExternalServiceException("Mapa nie jest skonfigurowana (brak klucza Geoapify).", notConfigured: true);
        HttpResponseMessage response;
        try { response = await http.GetAsync($"https://maps.geoapify.com/v1/tile/osm-bright/{z}/{x}/{y}.png?apiKey={Uri.EscapeDataString(key)}", ct); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        { throw new ExternalServiceException("Serwer map nie odpowiada."); }
        using (response)
        {
            if (response.StatusCode == HttpStatusCode.TooManyRequests) throw new ExternalServiceException("Wyczerpany dzienny limit map Geoapify.");
            if (!response.IsSuccessStatusCode) throw new ExternalServiceException("Serwer map zwrócił błąd.");
            return await response.Content.ReadAsByteArrayAsync(ct);
        }
    }
}
