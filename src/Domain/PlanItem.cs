namespace Domain;

public enum PlanItemKind { Sightseeing, Food, Activity, Transport, Other }

/// <summary>Punkt planu wyjazdu: co, kiedy i gdzie. Date = null – „Do zaplanowania” (pomysł bez dnia).</summary>
public class PlanItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateOnly? Date { get; set; }
    public TimeOnly? Time { get; set; }
    /// <summary>Kolejność w obrębie dnia (0, 1, 2…).</summary>
    public int Order { get; set; }
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public PlanItemKind Kind { get; set; } = PlanItemKind.Sightseeing;
    public int? DurationMinutes { get; set; }
    public string PlaceName { get; set; } = "";
    public string Address { get; set; } = "";
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public string? Link { get; set; }
}
