using System.Net;
using System.Text.Json;

namespace Api.External;

/// <summary>Średni kurs waluty z NBP (tabela A): zł za 1 jednostkę i data tabeli.</summary>
public record NbpRate(string Code, decimal Rate, DateOnly Date);

public interface INbpRates
{
    Task<NbpRate> Mid(string code, CancellationToken ct = default);
}

/// <summary>API NBP – darmowe, bez klucza. Ostatni opublikowany kurs średni (tabela A).</summary>
public class NbpRates(HttpClient http) : INbpRates
{
    public async Task<NbpRate> Mid(string code, CancellationToken ct = default)
    {
        HttpResponseMessage response;
        try { response = await http.GetAsync($"https://api.nbp.pl/api/exchangerates/rates/a/{Uri.EscapeDataString(code.ToLowerInvariant())}/?format=json", ct); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        { throw new ExternalServiceException("Serwer NBP nie odpowiada – wpisz kurs ręcznie."); }
        using (response)
        {
            if (response.StatusCode == HttpStatusCode.NotFound) throw new ExternalServiceException($"NBP nie podaje kursu {code}.");
            if (!response.IsSuccessStatusCode) throw new ExternalServiceException("Serwer NBP zwrócił błąd – wpisz kurs ręcznie.");
            return Parse(code, await response.Content.ReadAsStringAsync(ct));
        }
    }

    public static NbpRate Parse(string code, string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var r = doc.RootElement.GetProperty("rates")[0];
            return new(code.ToUpperInvariant(), r.GetProperty("mid").GetDecimal(),
                DateOnly.ParseExact(r.GetProperty("effectiveDate").GetString()!, "yyyy-MM-dd"));
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or IndexOutOfRangeException or FormatException or InvalidOperationException)
        { throw new ExternalServiceException("Nieczytelna odpowiedź NBP – wpisz kurs ręcznie."); }
    }
}
