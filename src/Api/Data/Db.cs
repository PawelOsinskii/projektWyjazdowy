using Domain;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Api.Data;

public class Db(DbContextOptions<Db> options, TimeProvider? clock = null) : DbContext(options), IDataProtectionKeyContext
{
    /// <summary>Dzisiejsza data (lokalnie) – w testach podmieniana przez własny TimeProvider.</summary>
    public DateOnly Today => DateOnly.FromDateTime(Now);

    /// <summary>Teraz (czas lokalny serwera).</summary>
    public DateTime Now => (clock ?? TimeProvider.System).GetLocalNow().DateTime;

    public DbSet<Trip> Trips => Set<Trip>();
    public DbSet<CostCategory> CostCategories => Set<CostCategory>();
    public DbSet<Person> People => Set<Person>();
    public DbSet<ParticipantMessage> Messages => Set<ParticipantMessage>();
    public DbSet<OrganizerProfile> Organizer => Set<OrganizerProfile>();
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<BoardingPassData> BoardingPasses => Set<BoardingPassData>();
    public DbSet<TicketFileData> TicketFiles => Set<TicketFileData>();
    /// <summary>Klucze sesji (Data Protection) – restart serwera nie wylogowuje.</summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    protected override void ConfigureConventions(ModelConfigurationBuilder b)
    {
        // Pieniądze i kursy: zawsze numeric(12,2) (kurs euro nadpisany niżej).
        b.Properties<decimal>().HavePrecision(12, 2);
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        // Osoby: PESEL i numery dokumentów zaszyfrowane (FieldCipher), dlatego kolumny dłuższe niż sam tekst.
        b.Entity<Person>(e =>
        {
            e.Property(x => x.FirstName).HasMaxLength(100);
            e.Property(x => x.LastName).HasMaxLength(100);
            e.Property(x => x.Phone).HasMaxLength(30);
            e.Property(x => x.Note).HasMaxLength(500);
            e.Property(x => x.Pesel).HasMaxLength(200).HasConversion(v => FieldCipher.Enc(v), v => FieldCipher.Dec(v));
            e.Ignore(x => x.FullName);
            e.Property(x => x.AccessTokenHash).HasMaxLength(64);
            e.HasIndex(x => x.AccessTokenHash).IsUnique();
            e.Property(x => x.AccessToken).HasMaxLength(200).HasDefaultValue("")
                .HasConversion(v => FieldCipher.Enc(v), v => FieldCipher.Dec(v));
            e.OwnsMany(x => x.Documents, d =>
            {
                d.ToTable("PersonDocuments");
                d.WithOwner().HasForeignKey("PersonId");
                d.HasKey(x => x.Id);
                d.Property(x => x.Id).ValueGeneratedNever();
                d.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
                d.Property(x => x.Number).HasMaxLength(200).HasConversion(v => FieldCipher.Enc(v), v => FieldCipher.Dec(v));
            });
        });
        // Wiadomości z panelu uczestnika: usunięcie osoby usuwa jej wiadomości, usunięcie wyjazdu tylko odpina.
        b.Entity<ParticipantMessage>(e =>
        {
            e.ToTable("Messages");
            e.Property(x => x.Text).HasMaxLength(1000);
            e.HasOne(x => x.Person).WithMany().HasForeignKey(x => x.PersonId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Trip>().WithMany().HasForeignKey(x => x.TripId).IsRequired(false).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => x.CreatedAt);
        });
        b.Entity<Account>(e =>
        {
            e.Property(x => x.Email).HasMaxLength(200);
            e.HasIndex(x => x.Email).IsUnique();
            e.Property(x => x.PasswordHash).HasMaxLength(300);
            e.Property(x => x.SessionStamp).HasMaxLength(40);
        });
        b.Entity<OrganizerProfile>(e =>
        {
            e.Property(x => x.GuestTokenHash).HasMaxLength(64);
            e.HasIndex(x => x.GuestTokenHash).IsUnique();
            e.Property(x => x.GuestToken).HasMaxLength(200).HasDefaultValue("")
                .HasConversion(v => FieldCipher.Enc(v), v => FieldCipher.Dec(v));
            e.ToTable("Organizer");
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.Phone).HasMaxLength(30);
        });
        // Rezerwacja: osoby i loty – usunięcie uczestnika lub lotu usuwa tylko powiązanie.
        b.Entity<Booking>(e =>
        {
            e.Property(x => x.Code).HasMaxLength(20);
            e.Property(x => x.Note).HasMaxLength(200);
            e.HasMany(x => x.Participants).WithMany().UsingEntity("BookingParticipant");
            e.HasMany(x => x.Flights).WithMany().UsingEntity("BookingFlight");
        });
        b.Entity<Trip>(e =>
        {
            e.Property(x => x.GuestPrice).HasColumnType("numeric(12,2)");
            e.Property(x => x.Deposit).HasColumnType("numeric(12,2)");
            e.Property(x => x.IncludedText).HasMaxLength(2000);
            e.Property(x => x.ExcludedText).HasMaxLength(2000);
            e.Property(x => x.RequiredDocument).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Theme).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.MaxPeople).HasDefaultValue(Guests.DefaultMaxPeople);
            e.Property(x => x.Name).HasMaxLength(200);
            e.Ignore(x => x.EurRate);
            e.OwnsMany(x => x.Rates, r =>
            {
                r.ToTable("TripRates");
                r.WithOwner().HasForeignKey("TripId");
                r.Property<Guid>("TripId");
                r.HasKey("TripId", nameof(CurrencyRate.Code));
                r.Property(x => x.Code).HasMaxLength(3);
                r.Property(x => x.Rate).HasPrecision(14, 6);
            });
            e.HasMany(x => x.Costs).WithOne().HasForeignKey("TripId").IsRequired().OnDelete(DeleteBehavior.Cascade);
            e.OwnsOne(x => x.Insurance, i =>
            {
                i.Property(x => x.Company).HasMaxLength(100).HasColumnName("InsuranceCompany").HasDefaultValue("");
                i.Property(x => x.Policy).HasMaxLength(50).HasColumnName("InsurancePolicy").HasDefaultValue("");
                i.Property(x => x.Phone).HasMaxLength(30).HasColumnName("InsurancePhone").HasDefaultValue("");
                i.Ignore(x => x.IsEmpty);
            });
            e.Navigation(x => x.Insurance).IsRequired();
            e.HasMany(x => x.Bookings).WithOne().HasForeignKey("TripId").IsRequired().OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Participants).WithOne().HasForeignKey("TripId").IsRequired().OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Flights).WithOne().HasForeignKey("TripId").IsRequired().OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Hotels).WithOne().HasForeignKey("TripId").IsRequired().OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.PlanItems).WithOne().HasForeignKey("TripId").IsRequired().OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Announcements).WithOne().HasForeignKey("TripId").IsRequired().OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Tickets).WithOne().HasForeignKey("TripId").IsRequired().OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.MeetingPlace).HasMaxLength(300);
            e.Property(x => x.MeetingNote).HasMaxLength(1000);
            e.Property(x => x.PackingText).HasMaxLength(Packing.MaxLength);
        });
        b.Entity<Announcement>(e =>
        {
            e.ToTable("Announcements");
            e.Property(x => x.Text).HasMaxLength(Meetings.MaxAnnouncementLength);
            e.Property(x => x.Id).ValueGeneratedNever();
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
            e.Property(x => x.Currency).HasMaxLength(3).HasDefaultValue(Currencies.Pln);
            e.HasMany(x => x.Rooms).WithOne().HasForeignKey("HotelId").IsRequired().OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<Room>(e =>
        {
            e.ToTable("HotelRooms");
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.Description).HasMaxLength(200);
            // Usunięcie uczestnika albo pokoju usuwa tylko przypisanie.
            e.HasMany(x => x.Participants).WithMany().UsingEntity("RoomParticipant");
        });
        b.Entity<Cost>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(200);
            e.Ignore(x => x.InEur);
            e.Property(x => x.Currency).HasMaxLength(3).HasDefaultValue(Currencies.Pln);
            // Rodzaju używanego w kosztach nie da się usunąć (API zwraca czytelny błąd, baza pilnuje na wszelki wypadek).
            e.HasOne(x => x.Category).WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Payments).WithOne().HasForeignKey("CostId").IsRequired().OnDelete(DeleteBehavior.Cascade);
            // Koszt z ceny hotelu (synchronizuje Domain; baza tylko odpina przy usunięciu hotelu).
            e.HasOne<Hotel>().WithMany().HasForeignKey(x => x.HotelId).IsRequired(false).OnDelete(DeleteBehavior.SetNull);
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
            e.Property(x => x.InsurancePolicy).HasMaxLength(50).HasDefaultValue("");
            // Usunięcie osoby z bazy jest możliwe tylko, gdy nie jest na żadnym wyjeździe (sprawdza API).
            e.HasOne(x => x.Person).WithMany().HasForeignKey(x => x.PersonId).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Payments).WithOne().HasForeignKey("ParticipantId").IsRequired().OnDelete(DeleteBehavior.Cascade);
            // Przypięcie do lotów wyjazdu; usunięcie lotu lub uczestnika usuwa tylko powiązanie.
            e.HasMany(x => x.Flights).WithMany().UsingEntity("ParticipantFlight");
            e.HasMany(x => x.CheckIns).WithOne().HasForeignKey("ParticipantId").IsRequired().OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<FlightCheckIn>(e =>
        {
            e.ToTable("FlightCheckIns");
            e.Ignore(x => x.HasPass);
            e.Property(x => x.PassContentType).HasMaxLength(50);
            e.Property(x => x.DoneBy).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.PassUploadedBy).HasConversion<string>().HasMaxLength(20);
            // Usunięcie lotu usuwa odprawy na niego; jedna odprawa na osobę i lot.
            e.HasOne<Flight>().WithMany().HasForeignKey(x => x.FlightId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex("ParticipantId", nameof(FlightCheckIn.FlightId)).IsUnique();
        });
        b.Entity<TripTicket>(e =>
        {
            e.ToTable("Tickets");
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.Title).HasMaxLength(Tickets.MaxTitle);
            e.Property(x => x.ContentType).HasMaxLength(50);
            // Usunięcie uczestnika usuwa jego bilety.
            e.HasOne<Participant>().WithMany().HasForeignKey(x => x.ParticipantId).IsRequired(false).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<TicketFileData>(e =>
        {
            e.ToTable("TicketFiles");
            e.HasOne<TripTicket>().WithOne().HasForeignKey<TicketFileData>(x => x.Id).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<BoardingPassData>(e =>
        {
            e.HasOne<FlightCheckIn>().WithOne().HasForeignKey<BoardingPassData>(x => x.Id).OnDelete(DeleteBehavior.Cascade);
        });

        // Identyfikatory nadaje aplikacja (Guid.NewGuid), nie baza – dzięki temu EF poprawnie
        // rozpoznaje nowe encje dodane do kolekcji, a w przyszłości ułatwi to tryb offline.
        foreach (var entity in b.Model.GetEntityTypes())
            entity.FindPrimaryKey()!.Properties[0].ValueGenerated = Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.Never;
    }
}
