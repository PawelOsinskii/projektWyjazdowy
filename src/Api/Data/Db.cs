using Domain;
using Microsoft.EntityFrameworkCore;

namespace Api.Data;

public class Db(DbContextOptions<Db> options, TimeProvider? clock = null) : DbContext(options)
{
    /// <summary>Dzisiejsza data (lokalnie) – w testach podmieniana przez własny TimeProvider.</summary>
    public DateOnly Today => DateOnly.FromDateTime((clock ?? TimeProvider.System).GetLocalNow().DateTime);

    public DbSet<Trip> Trips => Set<Trip>();
    public DbSet<CostCategory> CostCategories => Set<CostCategory>();

    protected override void ConfigureConventions(ModelConfigurationBuilder b)
    {
        // Pieniądze i kursy: zawsze numeric(12,2) (kurs euro nadpisany niżej).
        b.Properties<decimal>().HavePrecision(12, 2);
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Trip>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.EurRate).HasPrecision(12, 4);
            e.HasMany(x => x.Costs).WithOne().HasForeignKey("TripId").IsRequired().OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Participants).WithOne().HasForeignKey("TripId").IsRequired().OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Flights).WithOne().HasForeignKey("TripId").IsRequired().OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Hotels).WithOne().HasForeignKey("TripId").IsRequired().OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.PlanItems).WithOne().HasForeignKey("TripId").IsRequired().OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<PlanItem>(e =>
        {
            e.Property(x => x.Title).HasMaxLength(200);
            e.Property(x => x.Description).HasMaxLength(4000);
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.PlaceName).HasMaxLength(200);
            e.Property(x => x.Address).HasMaxLength(300);
            e.Property(x => x.Link).HasMaxLength(1000);
        });
        b.Entity<Flight>(e =>
        {
            e.Property(x => x.Number).HasMaxLength(20);
            e.Property(x => x.Airline).HasMaxLength(100);
            e.Property(x => x.FromCode).HasMaxLength(4);
            e.Property(x => x.ToCode).HasMaxLength(4);
            e.Property(x => x.FromCity).HasMaxLength(100);
            e.Property(x => x.ToCity).HasMaxLength(100);
        });
        b.Entity<Hotel>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.Address).HasMaxLength(300);
            e.Property(x => x.City).HasMaxLength(100);
            e.Property(x => x.MapsUrl).HasMaxLength(1000);
        });
        b.Entity<Cost>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(200);
            // Rodzaju używanego w kosztach nie da się usunąć (API zwraca czytelny błąd, baza pilnuje na wszelki wypadek).
            e.HasOne(x => x.Category).WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Payments).WithOne().HasForeignKey("CostId").IsRequired().OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<CostCategory>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(100);
            e.HasIndex(x => x.Name).IsUnique();
            e.HasData(CostCategory.Defaults.Select(c => new { c.Id, c.Name, c.SortOrder, c.BuiltIn }));
        });
        b.Entity<Participant>(e =>
        {
            e.Property(x => x.FullName).HasMaxLength(200);
            e.HasMany(x => x.Payments).WithOne().HasForeignKey("ParticipantId").IsRequired().OnDelete(DeleteBehavior.Cascade);
            // Przypięcie do lotów wyjazdu; usunięcie lotu lub uczestnika usuwa tylko powiązanie.
            e.HasMany(x => x.Flights).WithMany().UsingEntity("ParticipantFlight");
        });

        // Identyfikatory nadaje aplikacja (Guid.NewGuid), nie baza – dzięki temu EF poprawnie
        // rozpoznaje nowe encje dodane do kolekcji, a w przyszłości ułatwi to tryb offline.
        foreach (var entity in b.Model.GetEntityTypes())
            entity.FindPrimaryKey()!.Properties[0].ValueGenerated = Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.Never;
    }
}
