using System.Security.Cryptography;
using System.Text;

namespace Api.Data;

/// <summary>
/// Szyfrowanie wrażliwych pól w bazie (PESEL, numery dokumentów): AES-256-GCM, klucz z konfiguracji „Encryption:Key”
/// (32 bajty w base64, w user-secrets lub zmiennej środowiskowej – nigdy w repozytorium). Utrata klucza = utrata tych pól.
/// Zapis: „v1:” + base64(nonce 12 B | tag 16 B | szyfrogram). Pusty tekst zostaje pusty.
/// </summary>
public sealed class FieldCipher
{
    const string Prefix = "v1:";
    readonly byte[] key;

    public FieldCipher(byte[] key)
    {
        if (key.Length != 32) throw new ArgumentException("Klucz szyfrowania musi mieć 32 bajty.");
        this.key = key;
    }

    /// <summary>Klucz używany przez konwertery EF (ustawiany przy starcie API).</summary>
    public static FieldCipher? Current { get; set; }

    public static FieldCipher FromConfig(IConfiguration config)
    {
        var text = config["Encryption:Key"];
        if (string.IsNullOrWhiteSpace(text))
            throw new InvalidOperationException(
                "Brak klucza szyfrowania danych osób. Ustaw go: dotnet user-secrets set \"Encryption:Key\" \"<32 bajty w base64>\" --project src/Api");
        try { return new FieldCipher(Convert.FromBase64String(text)); }
        catch (FormatException) { throw new InvalidOperationException("Klucz Encryption:Key musi być w base64 (32 bajty)."); }
    }

    public string Encrypt(string plain)
    {
        if (plain.Length == 0) return "";
        var data = Encoding.UTF8.GetBytes(plain);
        var buf = new byte[12 + 16 + data.Length];
        var nonce = buf.AsSpan(0, 12);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(key, 16);
        aes.Encrypt(nonce, data, buf.AsSpan(28), buf.AsSpan(12, 16));
        return Prefix + Convert.ToBase64String(buf);
    }

    public string Decrypt(string stored)
    {
        if (stored.Length == 0) return "";
        if (!stored.StartsWith(Prefix)) throw new CryptographicException("Nieznany format zaszyfrowanego pola.");
        var buf = Convert.FromBase64String(stored[Prefix.Length..]);
        var plain = new byte[buf.Length - 28];
        using var aes = new AesGcm(key, 16);
        aes.Decrypt(buf.AsSpan(0, 12), buf.AsSpan(28), buf.AsSpan(12, 16), plain);
        return Encoding.UTF8.GetString(plain);
    }

    internal static string Enc(string v) => (Current ?? throw new InvalidOperationException("Szyfrowanie nie jest skonfigurowane.")).Encrypt(v);
    internal static string Dec(string v) => (Current ?? throw new InvalidOperationException("Szyfrowanie nie jest skonfigurowane.")).Decrypt(v);
}
