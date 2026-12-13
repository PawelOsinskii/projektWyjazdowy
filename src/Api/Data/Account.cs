namespace Api.Data;

/// <summary>Konto organizatora (logowanie e-mailem i hasłem). Hasło tylko jako skrót (PasswordHasher, PBKDF2).</summary>
public class Account
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Email { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    /// <summary>Zmienia się przy zmianie hasła – stare sesje (na innych urządzeniach) przestają działać.</summary>
    public string SessionStamp { get; set; } = Guid.NewGuid().ToString("N");
}
