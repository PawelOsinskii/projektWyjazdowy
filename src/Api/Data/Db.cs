using Domain;
using Microsoft.EntityFrameworkCore;

namespace Api.Data;

public class Db(DbContextOptions<Db> options) : DbContext(options)
{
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
        });
        b.Entity<Cost>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(200);
            // Rodzaju używanego w kosztach nie da się usunąć (API zwraca czytelny błąd, baza pilnuje na wszelki wypadek).
            e.HasOne(x => x.Category).WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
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
        });

        // Identyfikatory nadaje aplikacja (Guid.NewGuid), nie baza – dzięki temu EF poprawnie
        // rozpoznaje nowe encje dodane do kolekcji, a w przyszłości ułatwi to tryb offline.
        foreach (var entity in b.Model.GetEntityTypes())
            entity.FindPrimaryKey()!.Properties[0].ValueGenerated = Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.Never;
    }
}
