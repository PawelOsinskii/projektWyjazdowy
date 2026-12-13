namespace Domain;

/// <summary>Rodzaj kosztu ze słownika: wbudowany albo dodany przez użytkownika.</summary>
public class CostCategory
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public int SortOrder { get; set; } = CustomSortOrder;
    public bool BuiltIn { get; set; }

    /// <summary>Własne rodzaje są po wbudowanych, ale przed „Inne”; między sobą alfabetycznie.</summary>
    public const int CustomSortOrder = 500;

    public static readonly Guid OtherId = new("00000000-0000-0000-0000-000000000008");
    public static readonly Guid NightsId = new("00000000-0000-0000-0000-000000000002");

    public static IReadOnlyList<CostCategory> Defaults { get; } =
    [
        Make(1, "Loty"), Make(2, "Nocleg"), Make(3, "Paliwo i opłaty"), Make(4, "Transport na miejscu"),
        Make(5, "Bilety"), Make(6, "Jedzenie"), Make(7, "Ubezpieczenie"),
        new() { Id = OtherId, Name = "Inne", SortOrder = 1000, BuiltIn = true },
    ];

    static CostCategory Make(int n, string name) =>
        new() { Id = new($"00000000-0000-0000-0000-{n:D12}"), Name = name, SortOrder = n * 10, BuiltIn = true };
}
