using Api.Data;
using Api.Endpoints;
using Api.External;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton(TimeProvider.System);
// Klucz szyfrowania PESEL-u i numerów dokumentów (user-secrets „Encryption:Key”) – bez niego API nie wystartuje.
FieldCipher.Current = FieldCipher.FromConfig(builder.Configuration);
builder.Services.AddMemoryCache();
// Kursy NBP odświeżane codziennie od 12:00 (w testach wyłączone).
if (!builder.Configuration.GetValue<bool>("Nbp:DisableDailyRefresh"))
    builder.Services.AddHostedService<Api.External.NbpDailyRefresh>();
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
var app = builder.Build();

using (var scope = app.Services.CreateScope())
    scope.ServiceProvider.GetRequiredService<Db>().Database.Migrate();

app.UseExceptionHandler(new ExceptionHandlerOptions
{
    // W trybie Development minimal API rzuca wyjątek zamiast zwracać 400 – oddajemy jego kod zamiast 500.
    StatusCodeSelector = e => e is BadHttpRequestException b ? b.StatusCode : StatusCodes.Status500InternalServerError,
});
app.UseStatusCodePages();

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
app.MapNearbyEndpoints();
app.MapMapEndpoints();

app.Run();

public partial class Program;
