namespace Api.External;

/// <summary>Błąd usługi zewnętrznej z komunikatem dla użytkownika. NotConfigured – brak klucza w konfiguracji.</summary>
public class ExternalServiceException(string message, bool notConfigured = false) : Exception(message)
{
    public bool NotConfigured { get; } = notConfigured;

    public IResult ToProblem() => Results.Problem(statusCode: NotConfigured ? 503 : 502, title: Message);
}
