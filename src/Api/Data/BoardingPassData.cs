namespace Api.Data;

/// <summary>Plik karty pokładowej (osobno od odprawy, żeby wczytywanie wyjazdu nie pobierało plików). Id = Id odprawy.</summary>
public class BoardingPassData
{
    public Guid Id { get; set; }
    public byte[] Data { get; set; } = [];
}
