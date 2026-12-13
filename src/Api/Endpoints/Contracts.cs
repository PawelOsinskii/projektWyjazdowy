using Domain;

namespace Api.Endpoints;

// --- Żądania ---

public record TripInput(string? Name, bool Organized, int PlannedPayers, int Organizers,
    decimal? EurRate = null, decimal? PricePerPerson = null, decimal? TargetProfit = null);

/// <summary>Pusta nazwa = nazwa rodzaju.</summary>
public record CostInput(Guid CategoryId, string? Name, decimal Amount, bool InEur, bool PerPerson);

/// <summary>AmountDue = null – obowiązuje cena od osoby wyjazdu.</summary>
public record ParticipantInput(string? FullName, decimal? AmountDue);

/// <summary>PaidOn = null – dzisiaj.</summary>
public record PaymentInput(decimal Amount, DateOnly? PaidOn);

public record CategoryInput(string? Name);

// --- Odpowiedzi (wszystkie liczby wyliczone w Domain) ---

public record TripListItem(Guid Id, string Name, bool Organized, Summary Summary);

public record TripDetails(Guid Id, string Name, bool Organized, int PlannedPayers, int Organizers,
    decimal EurRate, decimal PricePerPerson, decimal TargetProfit, Summary Summary,
    IEnumerable<CostDto> Costs, IEnumerable<ParticipantDto> Participants)
{
    public static TripDetails From(Trip t, IReadOnlyCollection<CostCategory> categories) => new(
        t.Id, t.Name, t.Organized, t.PlannedPayers, t.Organizers, t.EurRate, t.PricePerPerson, t.TargetProfit,
        TripCalculator.Summarize(t),
        TripCalculator.SortedCosts(t, categories).Select(l => new CostDto(
            l.Cost.Id, l.Cost.CategoryId, categories.FirstOrDefault(c => c.Id == l.Cost.CategoryId)?.Name ?? "",
            l.Cost.Name, l.Cost.Amount, l.Cost.InEur, l.Cost.PerPerson, l.UnitPln, l.Multiplier, l.TotalPln)),
        t.Participants.OrderBy(p => p.FullName, StringComparer.Create(new("pl-PL"), true)).Select(p =>
        {
            var b = TripCalculator.Balance(p, t);
            return new ParticipantDto(p.Id, p.FullName, p.AmountDue, b.Due, b.Paid, b.Remaining,
                p.Payments.OrderBy(x => x.PaidOn).Select(x => new PaymentDto(x.Id, x.Amount, x.PaidOn)));
        }));
}

public record CostDto(Guid Id, Guid CategoryId, string CategoryName, string Name, decimal Amount, bool InEur,
    bool PerPerson, decimal UnitPln, int Multiplier, decimal TotalPln);

public record ParticipantDto(Guid Id, string FullName, decimal? AmountDue, decimal Due, decimal Paid,
    decimal Remaining, IEnumerable<PaymentDto> Payments);

public record PaymentDto(Guid Id, decimal Amount, DateOnly PaidOn);

public record CategoryDto(Guid Id, string Name, bool BuiltIn, bool InUse);
