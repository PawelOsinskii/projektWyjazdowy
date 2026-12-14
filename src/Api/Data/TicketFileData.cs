namespace Api.Data;

/// <summary>Zawartość pliku biletu / vouchera (osobna tabela – lista wyjazdu nie pobiera plików).</summary>
public class TicketFileData
{
    public Guid Id { get; set; }
    public byte[] Data { get; set; } = [];
}
