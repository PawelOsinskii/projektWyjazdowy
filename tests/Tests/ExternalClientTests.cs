using System.Net;
using System.Text;
using System.Text.Json;
using Api.External;
using Microsoft.Extensions.Options;
using Xunit;

/// <summary>Klienci usług zewnętrznych na podstawionym HTTP (bez sieci): adresy, nagłówki, odczyt odpowiedzi.</summary>
public class ExternalClientTests
{
    class Stub(HttpStatusCode status, string body = "") : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(request);
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    const string AeroDataBoxSample = """
    [{
      "number": "LO 351", "airline": { "name": "LOT - Polish Airlines" },
      "departure": { "airport": { "iata": "WAW", "name": "Warsaw Chopin", "municipalityName": "Warsaw" },
                     "scheduledTime": { "utc": "2027-02-12 08:40Z", "local": "2027-02-12 09:40+01:00" } },
      "arrival":   { "airport": { "iata": "SZG", "name": "Salzburg", "municipalityName": "Salzburg" },
                     "scheduledTime": { "utc": "2027-02-13 00:25Z", "local": "2027-02-13 01:25+01:00" } }
    }]
    """;

    static AeroDataBoxFlightLookup Flights(Stub stub, string? key = "klucz") =>
        new(new HttpClient(stub), Options.Create(new AeroDataBoxOptions { ApiKey = key }));

    [Fact]
    public async Task AeroDataBox_request_and_parsing()
    {
        var stub = new Stub(HttpStatusCode.OK, AeroDataBoxSample);
        var f = (await Flights(stub).Find("LO 351", new(2027, 2, 12))).Single();

        var r = stub.Requests.Single();
        Assert.StartsWith("https://aerodatabox.p.rapidapi.com/flights/number/LO351/2027-02-12", r.RequestUri!.ToString());
        Assert.Equal("klucz", r.Headers.GetValues("X-RapidAPI-Key").Single());
        Assert.Equal(new FlightInfo("LO 351", "LOT - Polish Airlines", "WAW", "Warsaw", "SZG", "Salzburg",
            new(2027, 2, 12), new(9, 40), new(2027, 2, 13), new(1, 25)), f);
    }

    [Fact]
    public async Task AeroDataBox_no_content_means_not_found() =>
        Assert.Empty(await Flights(new Stub(HttpStatusCode.NoContent)).Find("XX1", new(2027, 1, 1)));

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "nieprawidłowy")]
    [InlineData(HttpStatusCode.TooManyRequests, "limit")]
    [InlineData(HttpStatusCode.InternalServerError, "błąd")]
    public async Task AeroDataBox_errors_have_polish_messages(HttpStatusCode status, string fragment)
    {
        var e = await Assert.ThrowsAsync<ExternalServiceException>(() => Flights(new Stub(status)).Find("LO1", new(2027, 1, 1)));
        Assert.Contains(fragment, e.Message);
        Assert.False(e.NotConfigured);
    }

    [Fact]
    public async Task AeroDataBox_without_key_is_not_configured()
    {
        var stub = new Stub(HttpStatusCode.OK, "[]");
        var e = await Assert.ThrowsAsync<ExternalServiceException>(() => Flights(stub, key: null).Find("LO1", new(2027, 1, 1)));
        Assert.True(e.NotConfigured);
        Assert.Empty(stub.Requests);
    }

    [Fact]
    public void AeroDataBox_supports_older_local_time_field()
    {
        using var json = JsonDocument.Parse("""[{ "number": "FR 1", "departure": { "scheduledTimeLocal": "2027-03-01 06:05+01:00" }, "arrival": {} }]""");
        var f = AeroDataBoxFlightLookup.Parse(json.RootElement, new(2027, 3, 1)).Single();
        Assert.Equal(new TimeOnly(6, 5), f.DepartureTime);
        Assert.Null(f.ArrivalTime);
    }

    const string PlacesSample = """
    { "places": [{
        "id": "ChIJ_alpenhof_123", "displayName": { "text": "Hotel Alpenhof", "languageCode": "de" },
        "formattedAddress": "Dorfstraße 1, 5700 Zell am See, Austria",
        "googleMapsUri": "https://maps.google.com/?cid=1",
        "addressComponents": [ { "longText": "5700", "types": ["postal_code"] }, { "longText": "Zell am See", "types": ["locality", "political"] } ],
        "photos": [ { "name": "places/ChIJ_alpenhof_123/photos/abc" } ]
      }, { "id": "zly/id", "displayName": { "text": "Odrzucony" } }] }
    """;

    [Fact]
    public async Task Google_text_search_request_and_parsing()
    {
        var stub = new Stub(HttpStatusCode.OK, PlacesSample);
        var places = new GooglePlaceSearch(new HttpClient(stub), Options.Create(new GooglePlacesOptions { ApiKey = "g" }));
        var p = (await places.Search("Alpenhof")).Single();

        var r = stub.Requests.Single();
        Assert.Equal("https://places.googleapis.com/v1/places:searchText", r.RequestUri!.ToString());
        Assert.Equal("g", r.Headers.GetValues("X-Goog-Api-Key").Single());
        Assert.Contains("places.photos", r.Headers.GetValues("X-Goog-FieldMask").Single());
        Assert.Equal(new PlaceInfo("ChIJ_alpenhof_123", "Hotel Alpenhof", "Dorfstraße 1, 5700 Zell am See, Austria", "Zell am See",
            "https://maps.google.com/?cid=1", true), p);
    }

    [Fact]
    public async Task Google_without_key_is_not_configured()
    {
        var places = new GooglePlaceSearch(new HttpClient(new Stub(HttpStatusCode.OK)), Options.Create(new GooglePlacesOptions()));
        Assert.True((await Assert.ThrowsAsync<ExternalServiceException>(() => places.Search("x"))).NotConfigured);
    }
}
