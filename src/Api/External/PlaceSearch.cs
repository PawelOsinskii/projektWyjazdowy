using System.Globalization;
using System.Net;
using Domain;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Api.External;

public record PlaceInfo(string Name, string Address, string City, double Latitude, double Longitude);

public interface IPlaceSearch
{
    /// <summary>Miejsca pasujące do tekstu (nazwa i/lub adres hotelu, np. skopiowane z Bookinga).</summary>
    Task<IReadOnlyList<PlaceInfo>> Search(string query, CancellationToken ct = default);

    /// <summary>Miejsca z podanych kategorii w promieniu od punktu (najbliższe pierwsze).</summary>
    Task<IReadOnlyList<NearbyPlace>> Nearby(double latitude, double longitude, int radiusMeters,
        IReadOnlyCollection<string> categories, CancellationToken ct = default);
}

public class GeoapifyOptions
{
    /// <summary>Klucz Geoapify, darmowy bez karty (user-secrets: Geoapify:ApiKey).</summary>
    public string? ApiKey { get; set; }
}

/// <summary>Geoapify Geocoding API (dane OpenStreetMap): adres i współrzędne. Darmowe do 3000 zapytań dziennie.</summary>
public class GeoapifyPlaceSearch(HttpClient http, IOptions<GeoapifyOptions> options) : IPlaceSearch
{
    /// <summary>Najwięcej wyników jednego zapytania w pobliżu (40 miejsc = 2 jednostki darmowego limitu).</summary>
    public const int NearbyLimit = 40;

    public async Task<IReadOnlyList<PlaceInfo>> Search(string query, CancellationToken ct = default)
    {
        // Klucz musi być w adresie (tak działa Geoapify); logi HttpClient są wyciszone w appsettings.json.
        var url = "https://api.geoapify.com/v1/geocode/search?format=json&lang=pl&limit=5&text=" +
                  Uri.EscapeDataString(query) + "&apiKey=" + Uri.EscapeDataString(Key("Wyszukiwanie hoteli nie jest skonfigurowane (brak klucza Geoapify). Wpisz hotel ręcznie."));
        using var json = await Fetch(url, ct);
        return Parse(json.RootElement);
    }

    public async Task<IReadOnlyList<NearbyPlace>> Nearby(double latitude, double longitude, int radiusMeters,
        IReadOnlyCollection<string> categories, CancellationToken ct = default)
    {
        var key = Key("Wyszukiwanie atrakcji nie jest skonfigurowane (brak klucza Geoapify).");
        var lon = longitude.ToString("0.######", CultureInfo.InvariantCulture);
        var lat = latitude.ToString("0.######", CultureInfo.InvariantCulture);
        var url = "https://api.geoapify.com/v2/places?lang=pl&conditions=named&limit=" + NearbyLimit +
                  "&categories=" + string.Join(',', categories) +
                  $"&filter=circle:{lon},{lat},{radiusMeters}&bias=proximity:{lon},{lat}" +
                  "&apiKey=" + Uri.EscapeDataString(key);
        using var json = await Fetch(url, ct);
        return ParseNearby(json.RootElement);
    }

    string Key(string missing) =>
        string.IsNullOrWhiteSpace(options.Value.ApiKey) ? throw new ExternalServiceException(missing, notConfigured: true) : options.Value.ApiKey;

    async Task<JsonDocument> Fetch(string url, CancellationToken ct)
    {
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
            return await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        }
    }

    /// <summary>Odpowiedź Places API (GeoJSON): pomijamy miejsca bez nazwy lub współrzędnych.</summary>
    public static IReadOnlyList<NearbyPlace> ParseNearby(JsonElement root)
    {
        if (root.Get("features") is not { ValueKind: JsonValueKind.Array } features) return [];
        var list = new List<NearbyPlace>();
        foreach (var f in features.EnumerateArray())
        {
            if (f.Get("properties") is not { ValueKind: JsonValueKind.Object } p) continue;
            if (p.Str("name") is not { Length: > 0 } name) continue;
            if (p.Get("lat") is not { ValueKind: JsonValueKind.Number } lat || p.Get("lon") is not { ValueKind: JsonValueKind.Number } lon) continue;
            var categories = p.Get("categories") is { ValueKind: JsonValueKind.Array } c
                ? c.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).ToList()
                : [];
            var line1 = p.Str("address_line1") ?? "";
            var address = line1 == name ? p.Str("address_line2") ?? "" : p.Str("formatted") ?? line1;
            var website = p.Str("website") is { } w && (w.StartsWith("http://") || w.StartsWith("https://")) ? w : null;
            var wiki = p.Get("wiki_and_media") is { ValueKind: JsonValueKind.Object } wm ? wm : (JsonElement?)null;
            list.Add(new NearbyPlace(name, address, lat.GetDouble(), lon.GetDouble(), categories, website, p.Str("opening_hours"),
                wiki?.Str("wikidata"), wiki?.Str("wikipedia")));
        }
        return list;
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
