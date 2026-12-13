using Api.Data;
using Api.Endpoints;
using Api.External;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDbContext<Db>(o => o.UseNpgsql(builder.Configuration.GetConnectionString("Db")));
builder.Services.AddProblemDetails();

// Usługi zewnętrzne; klucze w user-secrets (dotnet user-secrets set "AeroDataBox:ApiKey" "...", "Geoapify:ApiKey").
builder.Services.Configure<AeroDataBoxOptions>(builder.Configuration.GetSection("AeroDataBox"));
builder.Services.Configure<GeoapifyOptions>(builder.Configuration.GetSection("Geoapify"));
builder.Services.AddHttpClient<IFlightLookup, AeroDataBoxFlightLookup>(c => c.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddHttpClient<IPlaceSearch, GeoapifyPlaceSearch>(c => c.Timeout = TimeSpan.FromSeconds(15));
var app = builder.Build();

using (var scope = app.Services.CreateScope())
    scope.ServiceProvider.GetRequiredService<Db>().Database.Migrate();

app.UseExceptionHandler();
app.UseStatusCodePages();

app.MapTripEndpoints();
app.MapCostEndpoints();
app.MapCategoryEndpoints();
app.MapParticipantEndpoints();
app.MapPlanEndpoints();
app.MapItineraryEndpoints();

app.Run();

public partial class Program;
