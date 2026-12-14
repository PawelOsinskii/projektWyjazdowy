using Api.Data;
using Api.Endpoints;
using Api.External;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton(TimeProvider.System);
// Klucz szyfrowania PESEL-u i numerów dokumentów (user-secrets „Encryption:Key”) – bez niego API nie wystartuje.
FieldCipher.Current = FieldCipher.FromConfig(builder.Configuration);
builder.Services.AddMemoryCache();
// Kursy NBP odświeżane codziennie od 12:00 (w testach wyłączone).
if (!builder.Configuration.GetValue<bool>("Nbp:DisableDailyRefresh"))
    builder.Services.AddHostedService<Api.External.NbpDailyRefresh>();
builder.Services.AddHostedService<Api.Endpoints.BoardingPassCleanup>();
builder.Services.AddDbContext<Db>(o => o.UseNpgsql(builder.Configuration.GetConnectionString("Db")));
builder.Services.AddProblemDetails(o => o.CustomizeProblemDetails = c =>
{
    // Nieczytelne dane w zapytaniu (zły JSON, złe kodowanie) – 400 z polskim opisem zamiast błędu serwera.
    if (c.ProblemDetails.Status == StatusCodes.Status400BadRequest && c.ProblemDetails.Title is null or "Bad Request")
        c.ProblemDetails.Title = "Niepoprawne dane w zapytaniu.";
});

// Usługi zewnętrzne; klucze w user-secrets (dotnet user-secrets set "AeroDataBox:ApiKey" "...", "Geoapify:ApiKey").
builder.Services.Configure<AeroDataBoxOptions>(builder.Configuration.GetSection("AeroDataBox"));
builder.Services.Configure<GeoapifyOptions>(builder.Configuration.GetSection("Geoapify"));
builder.Services.AddHttpClient<IFlightLookup, AeroDataBoxFlightLookup>(c => c.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddHttpClient<IPlaceSearch, GeoapifyPlaceSearch>(c => c.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddHttpClient<IMapTiles, GeoapifyMapTiles>(c => c.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddHttpClient<INbpRates, NbpRates>(c => c.Timeout = TimeSpan.FromSeconds(10));
builder.Services.AddHttpClient<IWikipedia, WikipediaClient>(c => c.Timeout = TimeSpan.FromSeconds(8));
builder.Services.AddHttpClient<IWeather, OpenMeteoWeather>(c => c.Timeout = TimeSpan.FromSeconds(10));

// Logowanie organizatora: ciasteczko (90 dni, przedłużane), bez logowania tylko panel uczestnika, mapa i /api/auth.
builder.Services.AddDataProtection().PersistKeysToDbContext<Db>().SetApplicationName("wyjazdy");
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(o =>
{
    o.Cookie.Name = "wyjazdy.auth";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Strict;
    o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    o.ExpireTimeSpan = TimeSpan.FromDays(90);
    o.SlidingExpiration = true;
    o.Events.OnRedirectToLogin = c => { c.Response.StatusCode = StatusCodes.Status401Unauthorized; return Task.CompletedTask; };
    o.Events.OnRedirectToAccessDenied = c => { c.Response.StatusCode = StatusCodes.Status403Forbidden; return Task.CompletedTask; };
    o.Events.OnValidatePrincipal = AuthEndpoints.ValidateSession;
});
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

// Limity zapytań z jednego adresu IP (ochrona przed atakiem i kosztami chmury); logowanie – osobno, ostrzej.
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.OnRejected = async (c, ct) =>
    {
        c.HttpContext.Response.ContentType = "application/problem+json";
        await c.HttpContext.Response.WriteAsync("{\"title\":\"Za dużo prób – odczekaj chwilę i spróbuj ponownie.\",\"status\":429}", ct);
    };
    o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(c =>
        RateLimitPartition.GetFixedWindowLimiter(Ip(c), _ => new FixedWindowRateLimiterOptions
            { PermitLimit = builder.Configuration.GetValue("Limits:PerMinute", 600), Window = TimeSpan.FromMinutes(1) }));
    // Wgrywanie kart pokładowych z panelu (bez logowania): najwyżej 20 plików na godzinę z jednego adresu.
    o.AddPolicy(CheckInEndpoints.UploadLimit, c =>
        RateLimitPartition.GetFixedWindowLimiter(Ip(c), _ => new FixedWindowRateLimiterOptions
            { PermitLimit = builder.Configuration.GetValue("Limits:UploadsPerHour", 20), Window = TimeSpan.FromHours(1) }));
    o.AddPolicy(AuthEndpoints.LoginLimit, c =>
        RateLimitPartition.GetFixedWindowLimiter(Ip(c), _ => new FixedWindowRateLimiterOptions
            { PermitLimit = builder.Configuration.GetValue("Limits:LoginPer15Min", 10), Window = TimeSpan.FromMinutes(15) }));
});
// Za pośrednikiem w chmurze (Cloud Run) prawdziwy adres klienta jest w X-Forwarded-For – tylko gdy włączone w konfiguracji.
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
});

var app = builder.Build();

using (var scope = app.Services.CreateScope())
    scope.ServiceProvider.GetRequiredService<Db>().Database.Migrate();

app.UseExceptionHandler(new ExceptionHandlerOptions
{
    // W trybie Development minimal API rzuca wyjątek zamiast zwracać 400 – oddajemy jego kod zamiast 500.
    StatusCodeSelector = e => e is BadHttpRequestException b ? b.StatusCode : StatusCodes.Status500InternalServerError,
});
app.UseStatusCodePages();
if (app.Configuration.GetValue<bool>("Proxy:Forwarded")) app.UseForwardedHeaders();
app.Use(async (c, next) =>
{
    c.Response.Headers.XContentTypeOptions = "nosniff";
    c.Response.Headers["Referrer-Policy"] = "no-referrer";
    c.Response.Headers.XFrameOptions = "DENY";
    await next();
});

// Frontend (zbudowany do wwwroot w obrazie Dockera): index.html i service worker zawsze świeże, pliki z hashem – na rok.
app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = c => c.Context.Response.Headers.CacheControl =
        c.Context.Request.Path.StartsWithSegments("/assets") ? "public, max-age=31536000, immutable" : "no-cache",
});
// Routing jawnie PO plikach statycznych: inaczej trasa zapasowa (index.html) zostaje wybrana wcześniej
// i pliki statyczne są pomijane – przeglądarka dostaje index.html zamiast JS/CSS (biały ekran).
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapAuthEndpoints();

app.MapTripEndpoints();
app.MapCostEndpoints();
app.MapCategoryEndpoints();
app.MapParticipantEndpoints();
app.MapPlanEndpoints();
app.MapItineraryEndpoints();
app.MapRateEndpoints();
app.MapBookingEndpoints();
app.MapPeopleEndpoints();
app.MapPanelEndpoints();
app.MapCheckInEndpoints();
app.MapGuestEndpoints();
app.MapNearbyEndpoints();
app.MapWeatherEndpoints();
app.MapMeetingEndpoints();
app.MapTicketEndpoints();
app.MapMapEndpoints();
app.MapFallbackToFile("{*path:regex(^(?!api/).*$)}", "index.html").AllowAnonymous();

app.Run();

public partial class Program
{
    static string Ip(HttpContext c) => c.Connection.RemoteIpAddress?.ToString() ?? "local";
}
