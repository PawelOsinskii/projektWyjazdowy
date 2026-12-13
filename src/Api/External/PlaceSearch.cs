using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Api.External;

public record PlaceInfo(string Name, string Address, string City, double Latitude, double Longitude);

public interface IPlaceSearch
{
    /// <summary>Miejsca pasujące do tekstu (nazwa i/lub adres hotelu, np. skopiowane z Bookinga).</summary>
    Task<IReadOnlyList<PlaceInfo>> Search(string query, CancellationToken ct = default);
}

public class GeoapifyOptions
{
    /// <summary>Klucz Geoapify, darmowy bez karty (user-secrets: Geoapify:ApiKey).</summary>
    public string? ApiKey { get; set; }
}

/// <summary>Geoapify Geocoding API (dane OpenStreetMap): adres i współrzędne. Darmowe do 3000 zapytań dziennie.</summary>
public class GeoapifyPlaceSearch(HttpClient http, IOptions<GeoapifyOptions> options) : IPlaceSearch
{
    public async Task<IReadOnlyList<PlaceInfo>> Search(string query, CancellationToken ct = default)
    {
        var key = options.Value.ApiKey;
        if (string.IsNullOrWhiteSpace(key))
            throw new ExternalServiceException("Wyszukiwanie hoteli nie jest skonfigurowane (brak klucza Geoapify). Wpisz hotel ręcznie.", notConfigured: true);

        // Klucz musi być w adresie (tak działa Geoapify); logi HttpClient są wyciszone w appsettings.json.
        var url = "https://api.geoapify.com/v1/geocode/search?format=json&lang=pl&limit=5&text=" +
                  Uri.EscapeDataString(query) + "&apiKey=" + Uri.EscapeDataString(key);
        HttpResponseMessage response;
        try { response = await http.GetAsync(url, ct); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        { throw new ExternalServiceException("Wyszukiwarka adresów nie odpowiada. Spróbuj później albo wpisz hotel ręcznie."); }

        using (response)
        {
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                throw new ExternalServiceException("Klucz Geoapify jest nieprawidłowy.");
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
                throw new ExternalServiceException("Wyczerpany dzienny limit Geoapify. Spróbuj jutro albo wpisz hotel ręcznie.");
            if (!response.IsSuccessStatusCode)
                throw new ExternalServiceException("Wyszukiwarka adresów zwróciła błąd. Spróbuj później albo wpisz hotel ręcznie.");
            using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            return Parse(json.RootElement);
        }
    }

    public static IReadOnlyList<PlaceInfo> Parse(JsonElement root)
    {
        if (root.Get("results") is not { ValueKind: JsonValueKind.Array } results) return [];
        var list = new List<PlaceInfo>();
        foreach (var r in results.EnumerateArray())
        {
            if (r.Get("lat") is not { ValueKind: JsonValueKind.Number } lat || r.Get("lon") is not { ValueKind: JsonValueKind.Number } lon) continue;
            var line1 = r.Str("address_line1") ?? "";
            var name = r.Str("name") ?? "";
            // Gdy wynik ma nazwę (np. hotel), address_line1 to zwykle ta nazwa – adres jest wtedy w address_line2.
            var address = name.Length > 0 && line1 == name ? r.Str("address_line2") ?? "" : r.Str("formatted") ?? line1;
            list.Add(new PlaceInfo(name, address, r.Str("city") ?? r.Str("town") ?? r.Str("village") ?? "", lat.GetDouble(), lon.GetDouble()));
        }
        return list;
    }
}
