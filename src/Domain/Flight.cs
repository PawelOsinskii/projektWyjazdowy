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
    /// <summary>Współrzędne z wyszukiwania (Geoapify) – dokładna pinezka w Mapach.</summary>
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    /// <summary>Wklejony link do Map Google (ma pierwszeństwo przed współrzędnymi).</summary>
    public string? MapsUrl { get; set; }
    /// <summary>Cena całkowita wpisana ręcznie (gdy hotel nie ma pokoi).</summary>
    public decimal? Price { get; set; }
    /// <summary>Waluta ceny hotelu i cen pokoi.</summary>
    public string Currency { get; set; } = Currencies.Pln;
    public List<Room> Rooms { get; set; } = [];
}

/// <summary>Pokój w hotelu: liczba miejsc, opis (np. łóżko małżeńskie), cena, przypisane osoby (nie wszystkie miejsca muszą być zajęte).</summary>
public class Room
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public int Beds { get; set; } = 2;
    public string Description { get; set; } = "";
    public decimal? Price { get; set; }
    public int SortOrder { get; set; }
    public List<Participant> Participants { get; set; } = [];
}
