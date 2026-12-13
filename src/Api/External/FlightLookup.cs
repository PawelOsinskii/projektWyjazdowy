using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Api.External;

/// <summary>Dane lotu z usługi zewnętrznej – w tym samym kształcie co formularz lotu.</summary>
public record FlightInfo(string Number, string Airline, string FromCode, string FromCity, string ToCode, string ToCity,
    DateOnly DepartureDate, TimeOnly? DepartureTime, DateOnly? ArrivalDate, TimeOnly? ArrivalTime);

public interface IFlightLookup
{
    /// <summary>Odcinki lotu o danym numerze w danym dniu (lokalna data wylotu). Pusta lista – nie znaleziono.</summary>
    Task<IReadOnlyList<FlightInfo>> Find(string number, DateOnly date, CancellationToken ct = default);
}

public class AeroDataBoxOptions
{
    /// <summary>Klucz RapidAPI (user-secrets: AeroDataBox:ApiKey).</summary>
    public string? ApiKey { get; set; }
}

/// <summary>AeroDataBox przez RapidAPI: GET /flights/number/{numer}/{data}.</summary>
public class AeroDataBoxFlightLookup(HttpClient http, IOptions<AeroDataBoxOptions> options) : IFlightLookup
{
    public const string Host = "aerodatabox.p.rapidapi.com";

    public async Task<IReadOnlyList<FlightInfo>> Find(string number, DateOnly date, CancellationToken ct = default)
    {
        var key = options.Value.ApiKey;
        if (string.IsNullOrWhiteSpace(key))
            throw new ExternalServiceException("Pobieranie lotów nie jest skonfigurowane (brak klucza AeroDataBox). Wpisz lot ręcznie.", notConfigured: true);

        var url = $"https://{Host}/flights/number/{Uri.EscapeDataString(number.Replace(" ", ""))}/{date:yyyy-MM-dd}" +
                  "?withAircraftImage=false&withLocation=false&dateLocalRole=Departure";
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add("X-RapidAPI-Key", key);
        request.Headers.Add("X-RapidAPI-Host", Host);

        HttpResponseMessage response;
        try { response = await http.SendAsync(request, ct); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        { throw new ExternalServiceException("Serwis z danymi lotów nie odpowiada. Spróbuj później albo wpisz lot ręcznie."); }

        using (response)
        {
            switch (response.StatusCode)
            {
                case HttpStatusCode.NoContent or HttpStatusCode.NotFound or HttpStatusCode.BadRequest:
                    return [];
                case HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden:
                    throw new ExternalServiceException("Klucz AeroDataBox jest nieprawidłowy albo nieaktywny.");
                case HttpStatusCode.TooManyRequests:
                    throw new ExternalServiceException("Wyczerpany limit zapytań AeroDataBox. Wpisz lot ręcznie.");
            }
            if (!response.IsSuccessStatusCode)
                throw new ExternalServiceException("Serwis z danymi lotów zwrócił błąd. Spróbuj później albo wpisz lot ręcznie.");
            using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            return Parse(json.RootElement, date);
        }
    }

    /// <summary>Odpowiedź AeroDataBox (tablica lotów) → FlightInfo. Czasy lokalne lotnisk, bez strefy.</summary>
    public static IReadOnlyList<FlightInfo> Parse(JsonElement root, DateOnly requestedDate)
    {
        if (root.ValueKind != JsonValueKind.Array) return [];
        var result = new List<FlightInfo>();
        foreach (var f in root.EnumerateArray())
        {
            var dep = f.Get("departure");
            var arr = f.Get("arrival");
            var depTime = LocalTime(dep);
            var arrTime = LocalTime(arr);
            var depDate = depTime is { } d ? DateOnly.FromDateTime(d) : requestedDate;
            DateOnly? arrDate = arrTime is { } a && DateOnly.FromDateTime(a) != depDate ? DateOnly.FromDateTime(a) : null;
            result.Add(new FlightInfo(
                Number: f.Str("number") ?? "",
                Airline: f.Get("airline").Str("name") ?? "",
                FromCode: dep.Get("airport").Str("iata") ?? "",
                FromCity: City(dep.Get("airport")),
                ToCode: arr.Get("airport").Str("iata") ?? "",
                ToCity: City(arr.Get("airport")),
                DepartureDate: depDate,
                DepartureTime: depTime is { } dt ? TimeOnly.FromDateTime(dt) : null,
                ArrivalDate: arrDate,
                ArrivalTime: arrTime is { } at ? TimeOnly.FromDateTime(at) : null));
        }
        return result;
    }

    static string City(JsonElement airport) =>
        airport.Str("municipalityName") ?? airport.Str("shortName") ?? airport.Str("name") ?? "";

    /// <summary>„2027-02-12 09:40+01:00” → 2027-02-12 09:40 (czas lokalny, strefa pominięta).</summary>
    static DateTime? LocalTime(JsonElement point)
    {
        var text = point.Get("scheduledTime").Str("local") ?? point.Str("scheduledTimeLocal")
                   ?? point.Get("revisedTime").Str("local");
        if (text is null || text.Length < 16) return null;
        return DateTime.TryParseExact(text[..16].Replace('T', ' '), "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var value) ? value : null;
    }
}

static class JsonExtensions
{
    public static JsonElement Get(this JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) ? v : default;

    public static string? Str(this JsonElement e, string name) =>
        e.Get(name) is { ValueKind: JsonValueKind.String } v && v.GetString() is { Length: > 0 } s ? s : null;
}
