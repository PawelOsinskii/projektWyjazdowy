using Api.Data;
using Domain;
using Microsoft.EntityFrameworkCore;

namespace Api.Endpoints;

public static class TripEndpoints
{
    public static void MapTripEndpoints(this IEndpointRouteBuilder app)
    {
        var trips = app.MapGroup("/api/trips");

        trips.MapGet("/", async (Db db) =>
        {
            var list = (await db.Trips.AsNoTracking().WithEverything().ToListAsync()).Select(t => (Trip: t, Period: TripPeriod.Of(t, db.Today)));
            return TripPeriod.Sort(list, x => x.Period, x => x.Trip.Name)
                .Select(x => new TripListItem(x.Trip.Id, x.Trip.Name, x.Trip.Organized, TripCalculator.Summarize(x.Trip), PeriodDto.From(x.Period),
                    x.Period.Status == TripStatus.Past ? null : CheckInAlertDto.From(x.Trip, db.Now),
                    ParticipantPanel.DaysUntil(x.Period, db.Today),
                    x.Trip.Organized ? Guests.Signed(x.Trip) : null, x.Trip.Organized ? x.Trip.MaxPeople : null,
                    ThemeDto.Name(TripThemes.For(x.Trip))));
        });

        trips.MapGet("/{id:guid}", async (Guid id, Db db) =>
            await db.LoadTrip(id) is { } t ? Results.Ok(await db.Details(t)) : Validation.NotFound("wyjazd"));

        trips.MapPost("/", async (TripInput n, Db db) =>
        {
            if (n.Id is { } id && await db.LoadTrip(id) is { } existing) return Results.Ok(await db.Details(existing));
            var v = Validate(n);
            if (!v.IsValid) return v.Problem();
            var t = new Trip { Id = n.Id ?? Guid.NewGuid(), Organized = n.Organized, ShowToGuests = n.Organized };
            Apply(t, n);
            db.Add(t);
            await db.SaveChangesAsync();
            return Results.Created($"/api/trips/{t.Id}", await db.Details(t));
        });

        // Rodzaju wyjazdu (organizowany/rodzinny) nie zmieniamy – pole Organized jest tu ignorowane.
        trips.MapPut("/{id:guid}", async (Guid id, TripInput n, Db db) =>
        {
            if (await db.LoadTrip(id) is not { } t) return Validation.NotFound("wyjazd");
            var v = Validate(n with { Organized = t.Organized });
            if (!v.IsValid) return v.Problem();
            Apply(t, n);
            await db.SaveChangesAsync();
            return Results.Ok(await db.Details(t));
        });

        // „Sprawdź cenę”: zysk i wpływy przy innej cenie – liczy Domain, niczego nie zapisuje.
        trips.MapPost("/{id:guid}/price/preview", async (Guid id, PriceInput n, Db db) =>
        {
            if (await db.LoadTrip(id) is not { } t) return Validation.NotFound("wyjazd");
            if (PriceError(t, n) is { } error) return error;
            return Results.Ok(new PricePreviewDto(TripCalculator.Summarize(t, n.Price, n.OverrideIndividual), TripCalculator.IndividualAmounts(t)));
        });

        // „Ustaw dla wszystkich”: cena od osoby (i opcjonalnie zamiast kwot indywidualnych).
        trips.MapPost("/{id:guid}/price", async (Guid id, PriceInput n, Db db) =>
        {
            if (await db.LoadTrip(id) is not { } t) return Validation.NotFound("wyjazd");
            if (PriceError(t, n) is { } error) return error;
            TripCalculator.SetPriceForAll(t, n.Price, n.OverrideIndividual);
            await db.SaveChangesAsync();
            return Results.Ok(await db.Details(t));
        });

        // Ubezpieczenie grupowe (osobno od ustawień wyjazdu, żeby zapis ustawień go nie czyścił).
        trips.MapPut("/{id:guid}/insurance", async (Guid id, InsuranceInput n, Db db) =>
        {
            if (await db.LoadTrip(id) is not { } t) return Validation.NotFound("wyjazd");
            var v = new Validation();
            foreach (var (field, value, max) in new[] { ("company", n.Company, 100), ("policy", n.Policy, 50), ("phone", n.Phone, 30) })
                if (value?.Trim().Length > max) v.Error(field, $"Najwyżej {max} znaków.");
            if (!v.IsValid) return v.Problem();
            t.Insurance = new Insurance { Company = n.Company?.Trim() ?? "", Policy = n.Policy?.Trim() ?? "", Phone = n.Phone?.Trim() ?? "" };
            await db.SaveChangesAsync();
            return Results.Ok(await db.Details(t));
        });

        // Motyw ilustracji: ręczny wybór albo null (dobierany sam z nazwy i planu).
        trips.MapPut("/{id:guid}/theme", async (Guid id, ThemeInput n, Db db) =>
        {
            if (await db.LoadTrip(id) is not { } t) return Validation.NotFound("wyjazd");
            if (string.IsNullOrEmpty(n.Theme)) t.Theme = null;
            else if (Enum.TryParse<TripTheme>(n.Theme, ignoreCase: true, out var theme) && Enum.IsDefined(theme)) t.Theme = theme;
            else return new Validation().Error("theme", "Nieznany motyw.").Problem();
            await db.SaveChangesAsync();
            return Results.Ok(await db.Details(t));
        });

        // Udostępnianie: strona gościa (limit, cena informacyjna, widoczność) i „Budżet potwierdzony” w panelu uczestnika.
        trips.MapPut("/{id:guid}/guests", async (Guid id, GuestInfoInput n, Db db) =>
        {
            if (await db.LoadTrip(id) is not { } t) return Validation.NotFound("wyjazd");
            var v = new Validation();
            if (!t.Organized) v.Error("showToGuests", "Udostępnianie jest tylko w wyjeździe organizowanym.");
            if (n.MaxPeople is < 1 or > 500) v.Error("maxPeople", "Limit miejsc: od 1 do 500 osób.");
            if (n.GuestPrice is < 0) v.Error("guestPrice", "Cena nie może być ujemna.");
            if (n.Deposit is < 0) v.Error("deposit", "Zaliczka nie może być ujemna.");
            if (n.Document is not null and not "" && DocumentNames.Parse(n.Document) is null) v.Error("document", "Nieznany dokument.");
            if ((n.Included ?? "").Length > 2000) v.Error("included", "Najwyżej 2000 znaków.");
            if ((n.Excluded ?? "").Length > 2000) v.Error("excluded", "Najwyżej 2000 znaków.");
            if (!v.IsValid) return v.Problem();
            if (n.Included is not null) t.IncludedText = n.Included.Trim();
            if (n.Excluded is not null) t.ExcludedText = n.Excluded.Trim();
            if (n.Document is not null) t.RequiredDocument = DocumentNames.Parse(n.Document);
            t.SignupDeadline = n.SignupDeadline;
            t.Deposit = n.Deposit is > 0 ? n.Deposit : null;
            t.DepositDue = t.Deposit is null ? null : n.DepositDue;
            t.MaxPeople = n.MaxPeople;
            t.GuestPrice = n.GuestPrice is > 0 ? n.GuestPrice : null;
            t.ShowToGuests = n.ShowToGuests;
            t.BudgetConfirmed = n.BudgetConfirmed;
            await db.SaveChangesAsync();
            return Results.Ok(await db.Details(t));
        });

        trips.MapDelete("/{id:guid}", async (Guid id, Db db) =>
            await db.Trips.Where(t => t.Id == id).ExecuteDeleteAsync() == 0
                ? Validation.NotFound("wyjazd")
                : Results.NoContent());
    }

    static IResult? PriceError(Trip t, PriceInput n)
    {
        if (!t.Organized) return new Validation().Error("price", "Cena od osoby jest tylko w wyjeździe organizowanym.").Problem();
        if (n.Price < 0) return new Validation().Error("price", "Cena nie może być ujemna.").Problem();
        return null;
    }

    static Validation Validate(TripInput n)
    {
        var v = new Validation().Required("name", n.Name, 200, "Nazwa wyjazdu");
        if (n.PlannedPayers < 1)
            v.Error("plannedPayers", n.Organized ? "Liczba płacących musi wynosić co najmniej 1." : "Liczba osób musi wynosić co najmniej 1.");
        if (n.PlannedPayers > 10_000) v.Error("plannedPayers", "Za duża liczba osób.");
        if (n.Organizers is < 0 or > 10_000) v.Error("organizers", "Liczba organizatorów nie może być ujemna.");
        if (n.EurRate is { } rate && (rate <= 0 || rate > 1000 || decimal.Round(rate, 6) != rate))
            v.Error("eurRate", "Kurs euro musi być większy od zera (najwyżej 6 miejsc po przecinku).");
        v.NotNegative("pricePerPerson", n.PricePerPerson, "Cena od osoby");
        v.NotNegative("targetProfit", n.TargetProfit, "Zakładany zysk");
        if (n.EndDate < n.StartDate) v.Error("endDate", "Koniec wyjazdu nie może być przed początkiem.");
        else if (n is { StartDate: { } s, EndDate: { } e } && e.DayNumber - s.DayNumber >= Itinerary.MaxDays)
            v.Error("endDate", $"Wyjazd może trwać najwyżej {Itinerary.MaxDays} dni.");
        return v;
    }

    static void Apply(Trip t, TripInput n)
    {
        t.Name = n.Name!.Trim();
        t.PlannedPayers = n.PlannedPayers;
        t.Organizers = t.Organized ? n.Organizers : 0;
        // Zgodność wstecz (stare zmiany z kolejki offline): kurs euro przy wyjeździe.
        if (n.EurRate is { } eur && eur != t.EurRate) t.EurRate = eur;
        t.PricePerPerson = n.PricePerPerson ?? t.PricePerPerson;
        t.TargetProfit = n.TargetProfit ?? t.TargetProfit;
        t.StartDate = n.StartDate;
        t.EndDate = n.EndDate;
    }

    // --- Pomocnicze, wspólne dla endpointów pod /api/trips/{id} ---

    public static IQueryable<Trip> WithEverything(this IQueryable<Trip> q) =>
        q.Include(t => t.Costs).ThenInclude(c => c.Payments)
         .Include(t => t.Participants).ThenInclude(p => p.Payments)
         .Include(t => t.Participants).ThenInclude(p => p.Flights)
         .Include(t => t.Participants).ThenInclude(p => p.CheckIns)
         .Include(t => t.Participants).ThenInclude(p => p.Person)
         .Include(t => t.Flights)
         .Include(t => t.Hotels).ThenInclude(h => h.Rooms).ThenInclude(r => r.Participants)
         .Include(t => t.PlanItems)
         .Include(t => t.Announcements)
         .Include(t => t.Tickets)
         .Include(t => t.Bookings).ThenInclude(b => b.Participants)
         .Include(t => t.Bookings).ThenInclude(b => b.Flights)
         .AsSplitQuery();

    /// <summary>
    /// Dodawanie z identyfikatorem od przeglądarki: null – można dodać; Ok – już jest w tym wyjeździe (powtórzone żądanie);
    /// 409 – identyfikator zajęty gdzie indziej.
    /// </summary>
    public static async Task<IResult?> Retried<T>(this Db db, Trip t, Guid? id, Func<Trip, bool> existsInTrip) where T : class =>
        id is not { } value ? null
        : existsInTrip(t) ? Results.Ok(await db.Details(t))
        : await db.Set<T>().FindAsync(value) is not null ? Validation.IdTaken()
        : null;

    public static Task<Trip?> LoadTrip(this Db db, Guid id) => db.Trips.WithEverything().FirstOrDefaultAsync(t => t.Id == id);

    public static async Task<TripDetails> Details(this Db db, Trip t) =>
        TripDetails.From(t, await db.CostCategories.AsNoTracking().ToListAsync(), db.Today, db.Now);
}
