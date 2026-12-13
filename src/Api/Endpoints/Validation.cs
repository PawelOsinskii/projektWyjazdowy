namespace Api.Endpoints;

/// <summary>Zbiera błędy walidacji i zamienia je na odpowiedź 400 (ValidationProblem) z polskimi komunikatami.</summary>
public class Validation
{
    /// <summary>Największa kwota mieszcząca się w numeric(12,2).</summary>
    public const decimal MaxAmount = 9_999_999_999.99m;

    readonly Dictionary<string, List<string>> errors = [];

    public bool IsValid => errors.Count == 0;

    public Validation Error(string field, string message)
    {
        (errors.TryGetValue(field, out var list) ? list : errors[field] = []).Add(message);
        return this;
    }

    public Validation Required(string field, string? value, int maxLength, string label)
    {
        if (string.IsNullOrWhiteSpace(value)) Error(field, $"{label} jest wymagana.");
        else if (value.Trim().Length > maxLength) Error(field, $"{label} może mieć najwyżej {maxLength} znaków.");
        return this;
    }

    public Validation Positive(string field, decimal value, string label = "Kwota")
    {
        if (value <= 0) Error(field, $"{label} musi być większa od zera.");
        else TooLarge(field, value, label);
        return this;
    }

    public Validation NotNegative(string field, decimal? value, string label = "Kwota")
    {
        if (value < 0) Error(field, $"{label} nie może być ujemna.");
        else if (value is { } v) TooLarge(field, v, label);
        return this;
    }

    void TooLarge(string field, decimal value, string label)
    {
        if (value > MaxAmount) Error(field, $"{label} jest za duża.");
        else if (decimal.Round(value, 2) != value) Error(field, $"{label} może mieć najwyżej 2 miejsca po przecinku.");
    }

    public IResult Problem() => Results.ValidationProblem(
        errors.ToDictionary(e => e.Key, e => e.Value.ToArray()), title: "Popraw zaznaczone pola.");

    public static IResult NotFound(string what) => Results.Problem(statusCode: 404, title: $"Nie znaleziono: {what}.");

    /// <summary>Identyfikator nadany przez przeglądarkę jest już użyty gdzie indziej (np. w innym wyjeździe).</summary>
    public static IResult IdTaken() => Results.Problem(statusCode: 409, title: "Ten identyfikator jest już użyty.");
}
