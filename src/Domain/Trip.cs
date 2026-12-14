namespace Domain;

public class Trip
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    /// <summary>true – organizowany (wpłaty, zysk); false – rodzinny (tylko koszty).</summary>
    public bool Organized { get; set; }
    /// <summary>Planowana liczba płacących (w wyjeździe rodzinnym: liczba osób).</summary>
    public int PlannedPayers { get; set; }
    /// <summary>Organizatorzy jadą, ale nie płacą. Tylko wyjazd organizowany.</summary>
    public int Organizers { get; set; }
    /// <summary>Kursy walut kosztów (zł za 1 jednostkę).</summary>
    public List<CurrencyRate> Rates { get; set; } = [];

    /// <summary>Skrót do kursu euro (testy i zgodność wstecz); nie jest osobno zapisywany w bazie.</summary>
    public decimal EurRate
    {
        get => Currencies.RateOf(this, "EUR") ?? 0;
        set => Currencies.SetRate(this, "EUR", value, null);
    }
    public decimal PricePerPerson { get; set; }
    /// <summary>Zakładany zysk – podstawa sugerowanej ceny.</summary>
    public decimal TargetProfit { get; set; }
    public List<Cost> Costs { get; set; } = [];
    public List<Participant> Participants { get; set; } = [];
    public List<Flight> Flights { get; set; } = [];
    public List<Hotel> Hotels { get; set; } = [];
    /// <summary>Daty wyjazdu (opcjonalne – bez nich dni wynikają z lotów, hoteli i punktów planu).</summary>
    public DateOnly? StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public List<PlanItem> PlanItems { get; set; } = [];
    /// <summary>Ubezpieczenie grupowe wyjazdu (wszystko opcjonalne).</summary>
    public Insurance Insurance { get; set; } = new();
    /// <summary>Rezerwacje lotów (numer PNR z osobami i lotami).</summary>
    public List<Booking> Bookings { get; set; } = [];

    /// <summary>Limit miejsc (płacących, bez organizatorów) – „zapisanych 8/20” dla gości.</summary>
    public int MaxPeople { get; set; } = Guests.DefaultMaxPeople;
    /// <summary>Cena pokazywana gościom – tylko informacja, nie wchodzi do budżetu ani zysku.</summary>
    public decimal? GuestPrice { get; set; }
    /// <summary>Wyjazd widoczny na stronie gościa (tylko organizowany).</summary>
    public bool ShowToGuests { get; set; }
    /// <summary>Zbiórka dla uczestników: miejsce, dzień, godzina, opis (np. „przy kasach LOT”).</summary>
    public string MeetingPlace { get; set; } = "";
    public DateOnly? MeetingDate { get; set; }
    public TimeOnly? MeetingTime { get; set; }
    public string MeetingNote { get; set; } = "";
    /// <summary>„Co zabrać” – jedna pozycja w linii (uczestnik odhacza u siebie w telefonie).</summary>
    public string PackingText { get; set; } = "";
    /// <summary>Bilety i vouchery (pliki) dla uczestników.</summary>
    public List<TripTicket> Tickets { get; set; } = [];
    /// <summary>Ogłoszenia organizatora dla uczestników.</summary>
    public List<Announcement> Announcements { get; set; } = [];
    /// <summary>„Co w cenie” dla gości – jedna pozycja w linii.</summary>
    public string IncludedText { get; set; } = "";
    /// <summary>„Poza ceną” dla gości – jedna pozycja w linii.</summary>
    public string ExcludedText { get; set; } = "";
    /// <summary>Wymagany dokument (dowód czy paszport); null – nie podano.</summary>
    public TravelDocument? RequiredDocument { get; set; }
    /// <summary>Zapisy do (włącznie).</summary>
    public DateOnly? SignupDeadline { get; set; }
    /// <summary>Zaliczka (zł) – informacja dla gości i uczestników, nie liczy się do budżetu.</summary>
    public decimal? Deposit { get; set; }
    public DateOnly? DepositDue { get; set; }
    /// <summary>Budżet potwierdzony: uczestnik widzi w panelu swoją kwotę do dopłaty (wcześniej „do potwierdzenia”).</summary>
    public bool BudgetConfirmed { get; set; }
    /// <summary>Motyw ilustracji wybrany ręcznie; null – dobierany sam (<see cref="TripThemes.Detect"/>).</summary>
    public TripTheme? Theme { get; set; }
}

/// <summary>Polisa wyjazdu: ubezpieczyciel, numer polisy, telefon alarmowy (centrum pomocy).</summary>
public class Insurance
{
    public string Company { get; set; } = "";
    public string Policy { get; set; } = "";
    public string Phone { get; set; } = "";
    public bool IsEmpty => Company.Length == 0 && Policy.Length == 0 && Phone.Length == 0;
}

public class Cost
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CategoryId { get; set; } = CostCategory.OtherId;
    public CostCategory? Category { get; set; }
    public string Name { get; set; } = "";
    /// <summary>Kwota w walucie kosztu.</summary>
    public decimal Amount { get; set; }
    /// <summary>Kod waluty (PLN, EUR, DKK…), przeliczana po kursie wyjazdu.</summary>
    public string Currency { get; set; } = Currencies.Pln;

    /// <summary>Skrót: koszt w euro (testy i zgodność wstecz); nie jest osobno zapisywany w bazie.</summary>
    public bool InEur
    {
        get => Currency == "EUR";
        set => Currency = value ? "EUR" : Currencies.Pln;
    }
    /// <summary>true – kwota za każdą osobę (płacący + organizatorzy); false – raz za grupę.</summary>
    public bool PerPerson { get; set; }
    /// <summary>Wpłaty na ten koszt (np. zaliczka i dopłata) – w walucie kosztu.</summary>
    public List<CostPayment> Payments { get; set; } = [];
    /// <summary>Termin zapłaty pozostałej kwoty (przy płatności automatycznej – dzień, w którym karta pobierze resztę).</summary>
    public DateOnly? DueDate { get; set; }
    /// <summary>Płatność automatyczna (np. karta przypisana do rezerwacji) – pobierze resztę w dniu <see cref="DueDate"/>.</summary>
    public bool AutoPay { get; set; }
    /// <summary>Koszt utworzony z ceny hotelu – kwotę i walutę zmienia się w hotelu.</summary>
    public Guid? HotelId { get; set; }
}

/// <summary>Wpłata na koszt (hotel, przewoźnik…): kwota w walucie kosztu i ile faktycznie zapłacono w złotych.</summary>
public class CostPayment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    /// <summary>Kwota w walucie kosztu (o tyle zmniejsza się reszta do zapłaty).</summary>
    public decimal Amount { get; set; }
    /// <summary>
    /// Ile zapłacono w złotych (np. ile pobrało z karty). Przy koszcie w obcej walucie wymagane – ta część kosztu
    /// od tej chwili nie zależy od kursu. Przy koszcie w zł równe Amount.
    /// </summary>
    public decimal AmountPln { get; set; }
    public DateOnly PaidOn { get; set; }
}

public class Participant
{
    public Guid Id { get; set; } = Guid.NewGuid();
    /// <summary>Osoba z bazy; null tylko w obliczeniach bez bazy (testy).</summary>
    public Guid? PersonId { get; set; }
    public Person? Person { get; set; }
    /// <summary>Imię i nazwisko – kopia z osoby (aktualizowana przy zmianie osoby).</summary>
    public string FullName { get; set; } = "";
    /// <summary>Indywidualna kwota; null – obowiązuje cena od osoby wyjazdu.</summary>
    public decimal? AmountDue { get; set; }
    /// <summary>Organizator albo jego rodzina: jedzie, ale nigdy nie płaci (do zapłaty 0, nie liczy się do płacących).</summary>
    public bool Organizer { get; set; }
    public List<Payment> Payments { get; set; } = [];
    /// <summary>Loty wyjazdu, którymi leci uczestnik (może mieć kilka, np. dolot z innego miasta).</summary>
    public List<Flight> Flights { get; set; } = [];
    /// <summary>Zrobione odprawy na loty (osobno na każdy lot) z ewentualną kartą pokładową.</summary>
    public List<FlightCheckIn> CheckIns { get; set; } = [];
    /// <summary>Własna polisa uczestnika (gdy nie jest objęty polisą grupową albo ma dodatkową).</summary>
    public string InsurancePolicy { get; set; } = "";
}

public class Payment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public decimal Amount { get; set; }
    public DateOnly PaidOn { get; set; }
}

/// <summary>Dokument potrzebny na wyjazd (informacja dla gości).</summary>
public enum TravelDocument { IdCard, Passport }
