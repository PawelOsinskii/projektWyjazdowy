using Api.Data;
using Api.Endpoints;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDbContext<Db>(o => o.UseNpgsql(builder.Configuration.GetConnectionString("Db")));
builder.Services.AddProblemDetails();
var app = builder.Build();

using (var scope = app.Services.CreateScope())
    scope.ServiceProvider.GetRequiredService<Db>().Database.Migrate();

app.UseExceptionHandler();
app.UseStatusCodePages();

app.MapTripEndpoints();
app.MapCostEndpoints();
app.MapCategoryEndpoints();
app.MapParticipantEndpoints();

app.Run();

public partial class Program;
