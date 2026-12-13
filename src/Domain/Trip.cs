namespace Domain;

public class Trip
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public bool Organized { get; set; }
    public int PlannedPayers { get; set; }
    public int Organizers { get; set; }
    public decimal EurRate { get; set; } = 4.30m;
    public decimal PricePerPerson { get; set; }
    public List<Cost> Costs { get; set; } = [];
    public List<Participant> Participants { get; set; } = [];
}

public class Cost
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Category { get; set; } = "Inne";
    public string Name { get; set; } = "";
    public decimal Amount { get; set; }
    public bool InEur { get; set; }
    public bool PerPerson { get; set; }
}

public class Participant
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string FullName { get; set; } = "";
    public decimal? AmountDue { get; set; }
    public List<Payment> Payments { get; set; } = [];
}

public class Payment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public decimal Amount { get; set; }
    public DateOnly PaidOn { get; set; }
}
