using Domain;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDbContext<Db>(o => o.UseNpgsql(builder.Configuration.GetConnectionString("Db")));
var app = builder.Build();

using (var scope = app.Services.CreateScope())
    scope.ServiceProvider.GetRequiredService<Db>().Database.EnsureCreated(); // później: migracje

var trips = app.MapGroup("/api/trips");
trips.MapGet("/", async (Db db) =>
    (await db.Trips.Include(t => t.Costs).Include(t => t.Participants).ThenInclude(p => p.Payments).ToListAsync())
        .Select(t => new { t.Id, t.Name, t.Organized, Summary = TripCalculator.Summarize(t) }));

trips.MapPost("/", async (NewTrip n, Db db) =>
{
    if (string.IsNullOrWhiteSpace(n.Name) || n.Payers < 1 || n.Organizers < 0) return Results.BadRequest();
    var t = new Trip { Name = n.Name.Trim(), Organized = n.Organized, PlannedPayers = n.Payers, Organizers = n.Organizers };
    db.Add(t);
    await db.SaveChangesAsync();
    return Results.Ok(t.Id);
});

trips.MapPost("/{id:guid}/costs", async (Guid id, NewCost n, Db db) =>
{
    var t = await db.Trips.Include(x => x.Costs).FirstOrDefaultAsync(x => x.Id == id);
    if (t is null) return Results.NotFound();
    if (n.Amount <= 0) return Results.BadRequest();
    var cost = new Cost { Name = n.Name, Amount = n.Amount };
    t.Costs.Add(cost);
    db.Entry(cost).State = EntityState.Added;
    await db.SaveChangesAsync();
    return Results.Ok(cost.Id);
});

app.Run();

record NewTrip(string Name, bool Organized, int Payers, int Organizers);
record NewCost(string Name, decimal Amount);

class Db(DbContextOptions<Db> options) : DbContext(options)
{
    public DbSet<Trip> Trips => Set<Trip>();
}
