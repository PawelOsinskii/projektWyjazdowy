using System.Net.Http.Headers;
using System.Text.Json;
using Domain;

namespace Api.External;

/// <summary>Pełniejszy opis atrakcji: wstęp artykułu i miniaturka.</summary>
public record WikiSummary(string Title, string Extract, string? ImageUrl, string Url);

/// <summary>Opisy atrakcji z Wikidanych i Wikipedii (darmowe, bez klucza).</summary>
public interface IWikipedia
{
    /// <summary>Krótkie opisy i artykuły pl/en dla identyfikatorów Wikidanych (brak – nie ma w wyniku).</summary>
    Task<IReadOnlyDictionary<string, (string? Description, IReadOnlyDictionary<string, string> Sitelinks)>> Entities(
        IReadOnlyCollection<string> ids, CancellationToken ct = default);

    Task<WikiSummary?> Summary(WikiArticle article, CancellationToken ct = default);
}

public class WikipediaClient : IWikipedia
{
    readonly HttpClient http;

    public WikipediaClient(HttpClient http)
    {
        this.http = http;
        // Wikimedia wymaga opisowego User-Agent (bez danych osobowych).
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("WyjazdyTripPlanner", "1.0"));
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("(private trip planner)"));
    }

    public async Task<IReadOnlyDictionary<string, (string? Description, IReadOnlyDictionary<string, string> Sitelinks)>> Entities(
        IReadOnlyCollection<string> ids, CancellationToken ct = default)
    {
        var result = new Dictionary<string, (string?, IReadOnlyDictionary<string, string>)>();
        foreach (var chunk in ids.Where(Wiki.IsWikidataId).Distinct().Chunk(50))
        {
            var url = "https://www.wikidata.org/w/api.php?action=wbgetentities&format=json&props=descriptions%7Csitelinks"
                + "&languages=pl%7Cen&sitefilter=plwiki%7Cenwiki&ids=" + string.Join("%7C", chunk);
            using var doc = await Get(url, ct);
            if (doc?.RootElement.TryGetProperty("entities", out var entities) != true) continue;
            foreach (var e in entities.EnumerateObject())
                result[e.Name] = ParseEntity(e.Value);
        }
        return result;
    }

    public static (string? Description, IReadOnlyDictionary<string, string> Sitelinks) ParseEntity(JsonElement e)
    {
        var descriptions = new Dictionary<string, string>();
        if (e.TryGetProperty("descriptions", out var d) && d.ValueKind == JsonValueKind.Object)
            foreach (var p in d.EnumerateObject())
                if (p.Value.TryGetProperty("value", out var v) && v.ValueKind == JsonValueKind.String) descriptions[p.Name] = v.GetString()!;
        var links = new Dictionary<string, string>();
        if (e.TryGetProperty("sitelinks", out var s) && s.ValueKind == JsonValueKind.Object)
            foreach (var p in s.EnumerateObject())
                if (p.Name.EndsWith("wiki") && p.Value.TryGetProperty("title", out var t) && t.ValueKind == JsonValueKind.String)
                    links[p.Name[..^4]] = t.GetString()!;
        return (Wiki.Description(descriptions), links);
    }

    public async Task<WikiSummary?> Summary(WikiArticle a, CancellationToken ct = default)
    {
        var url = $"https://{a.Lang}.wikipedia.org/api/rest_v1/page/summary/{Uri.EscapeDataString(a.Title.Replace(' ', '_'))}";
        using var doc = await Get(url, ct);
        return doc is null ? null : ParseSummary(doc.RootElement, a);
    }

    public static WikiSummary? ParseSummary(JsonElement r, WikiArticle a)
    {
        if (r.TryGetProperty("type", out var type) && type.GetString() == "disambiguation") return null;
        if (!r.TryGetProperty("extract", out var ex) || ex.ValueKind != JsonValueKind.String || ex.GetString()!.Trim().Length == 0) return null;
        string? image = r.TryGetProperty("thumbnail", out var th) && th.TryGetProperty("source", out var src)
            && src.GetString() is { } s && s.StartsWith("https://upload.wikimedia.org/") ? s : null;
        var title = r.TryGetProperty("title", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString()! : a.Title;
        return new WikiSummary(title, Wiki.Shorten(ex.GetString()!, 1200), image, a.Url);
    }

    async Task<JsonDocument?> Get(string url, CancellationToken ct)
    {
        try
        {
            using var r = await http.GetAsync(url, ct);
            if (!r.IsSuccessStatusCode) return null;
            return await JsonDocument.ParseAsync(await r.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException) { return null; }
    }
}
