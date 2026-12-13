using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;

namespace Api.External;

public record PlaceInfo(string PlaceId, string Name, string Address, string City, string? MapsUrl, bool HasPhoto);

public record PlacePhoto(byte[] Bytes, string ContentType);

public interface IPlaceSearch
{
    Task<IReadOnlyList<PlaceInfo>> Search(string query, CancellationToken ct = default);
    /// <summary>Miniaturka miejsca pobierana na bieżąco (regulamin Google nie pozwala jej zapisywać). null – brak zdjęcia.</summary>
    Task<PlacePhoto?> Photo(string placeId, CancellationToken ct = default);
}

public class GooglePlacesOptions
{
    /// <summary>Klucz Google Maps Platform z włączonym Places API (New) (user-secrets: GooglePlaces:ApiKey).</summary>
    public string? ApiKey { get; set; }
}

public static partial class PlaceIds
{
    [GeneratedRegex("^[A-Za-z0-9_-]{10,300}$")]
    public static partial Regex Pattern();
}

/// <summary>Google Places API (New): Text Search + Place Photos.</summary>
public class GooglePlaceSearch(HttpClient http, IOptions<GooglePlacesOptions> options) : IPlaceSearch
{
    const string Base = "https://places.googleapis.com/v1/";
    const string SearchFields = "places.id,places.displayName,places.formattedAddress,places.googleMapsUri,places.photos,places.addressComponents";

    string Key => string.IsNullOrWhiteSpace(options.Value.ApiKey)
        ? throw new ExternalServiceException("Wyszukiwanie hoteli nie jest skonfigurowane (brak klucza Google Places). Wpisz hotel ręcznie.", notConfigured: true)
        : options.Value.ApiKey;

    public async Task<IReadOnlyList<PlaceInfo>> Search(string query, CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Base + "places:searchText")
        {
            Content = JsonContent.Create(new { textQuery = query, languageCode = "pl", maxResultCount = 5 }),
        };
        request.Headers.Add("X-Goog-Api-Key", Key);
        request.Headers.Add("X-Goog-FieldMask", SearchFields);
        using var json = await Send(request, ct);
        return json is null ? [] : Parse(json.RootElement);
    }

    public async Task<PlacePhoto?> Photo(string placeId, CancellationToken ct = default)
    {
        using var details = new HttpRequestMessage(HttpMethod.Get, Base + "places/" + placeId);
        details.Headers.Add("X-Goog-Api-Key", Key);
        details.Headers.Add("X-Goog-FieldMask", "photos");
        using var json = await Send(details, ct);
        var photos = json?.RootElement.Get("photos");
        if (photos is not { ValueKind: JsonValueKind.Array } list || list.GetArrayLength() == 0) return null;
        var name = list[0].Str("name");
        if (name is null) return null;

        using var media = new HttpRequestMessage(HttpMethod.Get, Base + name + "/media?maxWidthPx=480&maxHeightPx=320");
        media.Headers.Add("X-Goog-Api-Key", Key);
        try
        {
            using var response = await http.SendAsync(media, ct);
            if (!response.IsSuccessStatusCode) return null;
            return new PlacePhoto(await response.Content.ReadAsByteArrayAsync(ct),
                response.Content.Headers.ContentType?.MediaType ?? "image/jpeg");
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { return null; }
    }

    async Task<JsonDocument?> Send(HttpRequestMessage request, CancellationToken ct)
    {
        HttpResponseMessage response;
        try { response = await http.SendAsync(request, ct); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        { throw new ExternalServiceException("Google nie odpowiada. Spróbuj później albo wpisz hotel ręcznie."); }
        using (response)
        {
            if (response.StatusCode == HttpStatusCode.NotFound) return null;
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                throw new ExternalServiceException("Klucz Google Places jest nieprawidłowy albo Places API (New) nie jest włączone.");
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
                throw new ExternalServiceException("Przekroczony limit zapytań Google. Spróbuj później.");
            if (!response.IsSuccessStatusCode)
                throw new ExternalServiceException("Google zwrócił błąd. Spróbuj później albo wpisz hotel ręcznie.");
            return await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        }
    }

    public static IReadOnlyList<PlaceInfo> Parse(JsonElement root)
    {
        if (root.Get("places") is not { ValueKind: JsonValueKind.Array } places) return [];
        return places.EnumerateArray()
            .Where(p => p.Str("id") is { } id && PlaceIds.Pattern().IsMatch(id))
            .Select(p => new PlaceInfo(
                PlaceId: p.Str("id")!,
                Name: p.Get("displayName").Str("text") ?? "",
                Address: p.Str("formattedAddress") ?? "",
                City: City(p.Get("addressComponents")),
                MapsUrl: p.Str("googleMapsUri"),
                HasPhoto: p.Get("photos") is { ValueKind: JsonValueKind.Array } ph && ph.GetArrayLength() > 0))
            .ToList();
    }

    static string City(JsonElement components)
    {
        if (components.ValueKind != JsonValueKind.Array) return "";
        foreach (var type in new[] { "locality", "postal_town", "administrative_area_level_3" })
            foreach (var c in components.EnumerateArray())
                if (c.Get("types") is { ValueKind: JsonValueKind.Array } types && types.EnumerateArray().Any(t => t.GetString() == type))
                    return c.Str("longText") ?? "";
        return "";
    }
}
