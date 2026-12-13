namespace Domain;

/// <summary>Lot wyjazdu. Daty i godziny lokalne (tak jak na bilecie), bez stref czasowych.</summary>
public class Flight
{
    public Guid Id { get; set; } = Guid.NewGuid();
    /// <summary>Numer lotu, np. „LO 351”.</summary>
    public string Number { get; set; } = "";
    public string Airline { get; set; } = "";
    /// <summary>Kod IATA lotniska wylotu, np. „WAW”.</summary>
    public string FromCode { get; set; } = "";
    public string FromCity { get; set; } = "";
    public string ToCode { get; set; } = "";
    public string ToCity { get; set; } = "";
    public DateOnly DepartureDate { get; set; }
    public TimeOnly? DepartureTime { get; set; }
    /// <summary>Data przylotu, jeśli inna niż wylotu (lot nocny).</summary>
    public DateOnly? ArrivalDate { get; set; }
    public TimeOnly? ArrivalTime { get; set; }
}

public class Hotel
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Address { get; set; } = "";
    public string City { get; set; } = "";
    public DateOnly? CheckIn { get; set; }
    public DateOnly? CheckOut { get; set; }
    /// <summary>Identyfikator miejsca w Google (jedyna dana z Google, którą wolno przechowywać na stałe).</summary>
    public string? GooglePlaceId { get; set; }
    /// <summary>Link do profilu w Mapach Google (z wyszukiwania albo wklejony).</summary>
    public string? MapsUrl { get; set; }
}
