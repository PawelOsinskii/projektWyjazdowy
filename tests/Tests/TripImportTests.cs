using Domain;
using Xunit;

/// <summary>Import lotów, uczestników, hoteli i kosztów z odpowiedzi Claude.</summary>
public class TripImportTests
{
    static readonly Person Mariusz = new() { FirstName = "Mariusz", LastName = "Zieliński" };

    const string Answer = """
        Oto dane:
        ```json
        {
          "flights": [
            { "number": "LO 573", "airline": "LOT", "fromCode": "waw", "fromCity": "Warszawa", "toCode": "BEG", "toCity": "Belgrad",
              "date": "2027-06-16", "departure": "14:55", "arrivalDate": "2027-06-16", "arrival": "16:35" },
            { "number": "LO572", "date": "2027-06-20", "departure": "14:00" },
            { "number": "XX1", "date": "zła" }
          ],
          "participants": [
            { "name": " mariusz  zieliński ", "flights": "all", "payments": [ { "amount": 900, "date": "2026-12-14" } ] },
            { "name": "Krzysztof Lewandowski", "amountDue": 1300, "bookingCode": "xaxr6e", "flights": ["LO573", "FR1"] },
            { "name": "Paweł Kamiński", "organizer": true, "amountDue": 500 },
            { "name": "Krzysztof Lewandowski" }
          ],
          "hotels": [
            { "name": "Nobel Gallery Hotel", "city": "Belgrad", "checkIn": "2027-06-16", "checkOut": "2027-06-20", "price": 999, "currency": "eur",
              "rooms": [ { "name": "Dwuosobowy 1", "beds": 2, "price": 754.28, "people": ["Paweł Kamiński", "Nieznany Ktoś"] } ] }
          ],
          "costs": [
            { "category": "loty", "name": "Loty", "amount": 5846.90, "payments": [ { "amount": 5846.90, "date": "2026-12-14" } ] },
            { "category": "Wycieczki", "name": "Bus", "amount": 100, "currency": "EUR", "payments": [ { "amount": 50 } ] },
            { "name": "Bez kwoty" }
          ]
        }
        ```
        """;

    static TripImportResult Parse(Trip? t = null) =>
        TripImport.Parse(t ?? new Trip(), [Mariusz], CostCategory.Defaults, Answer);

    [Fact]
    public void Reads_flights_with_normalized_codes_and_skips_bad_ones()
    {
        var r = Parse();
        Assert.Equal(["LO 573", "LO572"], r.Flights.Select(f => f.Number));
        Assert.Equal(("WAW", new TimeOnly(14, 55)), (r.Flights[0].FromCode, r.Flights[0].DepartureTime!.Value));
        Assert.Contains(r.Warnings, w => w.Contains("XX1"));
    }

    [Fact]
    public void Participants_match_people_base_and_flights_by_number()
    {
        var r = Parse();
        Assert.Equal(3, r.Participants.Count);                        // duplikat pominięty
        var m = r.Participants[0];
        Assert.Equal(("mariusz zieliński", Mariusz.Id), (m.FullName, m.PersonId!.Value));
        Assert.Equal([new ImportRef(null, 0), new ImportRef(null, 1)], m.Flights);   // "all"
        Assert.Equal(900, m.Payments.Single().Amount);
        var k = r.Participants[1];
        Assert.Null(k.PersonId);                                       // nowa osoba
        Assert.Equal(("XAXR6E", 1300m), (k.BookingCode!, k.AmountDue!.Value));
        Assert.Equal([new ImportRef(null, 0)], k.Flights);              // "LO573" = "LO 573"
        Assert.Contains(r.Warnings, w => w.Contains("FR1"));
        Assert.Null(r.Participants[2].AmountDue);                       // organizator nie płaci
    }

    [Fact]
    public void Hotel_with_rooms_has_no_manual_price_and_room_people_point_to_participants()
    {
        var h = Parse().Hotels.Single();
        Assert.Equal(("EUR", (decimal?)null), (h.Currency, h.Price));
        var room = h.Rooms.Single();
        Assert.Equal([new ImportRef(null, 2)], room.People);
        Assert.Contains(Parse().Warnings, w => w.Contains("Nieznany Ktoś"));
    }

    [Fact]
    public void Costs_get_category_by_name_and_foreign_payment_needs_pln()
    {
        var r = Parse();
        Assert.Equal(2, r.Costs.Count);
        Assert.Equal((CostCategory.Defaults[0].Id, 5846.90m), (r.Costs[0].CategoryId, r.Costs[0].Payments.Single().Amount));
        Assert.Equal(CostCategory.OtherId, r.Costs[1].CategoryId);
        Assert.Empty(r.Costs[1].Payments);
        Assert.Contains(r.Warnings, w => w.Contains("Wycieczki"));
        Assert.Contains(r.Warnings, w => w.Contains("bez kwoty w zł"));
        Assert.Contains(r.Warnings, w => w.Contains("Bez kwoty"));
    }

    [Fact]
    public void Existing_flights_hotels_participants_and_costs_are_marked()
    {
        var flight = new Flight { Number = "LO573", DepartureDate = new(2027, 6, 16) };
        var t = new Trip
        {
            Flights = [flight],
            Hotels = [new() { Name = "Nobel Gallery Hotel", CheckIn = new(2027, 6, 16) }],
            Participants = [new() { FullName = "Paweł Kamiński", Organizer = true }],
            Costs = [new() { Name = "Loty", Amount = 5846.90m }],
        };
        var r = Parse(t);
        Assert.True(r.Flights[0].Exists);
        Assert.Equal([new ImportRef(flight.Id, null), new ImportRef(null, 1)], r.Participants[0].Flights);   // istniejący + nowy
        Assert.Equal(t.Participants[0].Id, r.Participants[2].ExistingParticipantId);
        Assert.Equal([new ImportRef(t.Participants[0].Id, null)], r.Hotels.Single().Rooms.Single().People);
        Assert.True(r.Hotels.Single().Exists);
        Assert.True(r.Costs[0].Exists);
    }

    [Fact]
    public void Missing_or_broken_json_gives_a_clear_warning()
    {
        Assert.Contains("Nie znaleziono", TripImport.Parse(new Trip(), [], CostCategory.Defaults, "nic tu nie ma").Warnings.Single());
        Assert.Contains("uszkodzone", TripImport.Parse(new Trip(), [], CostCategory.Defaults, "{ \"flights\": [ }").Warnings.Single());
    }

    [Fact]
    public void Prompt_lists_existing_flights_and_has_no_amounts_or_names()
    {
        var t = new Trip { Name = "Belgrad", PricePerPerson = 3987, Flights = [new() { Number = "LO573", DepartureDate = new(2027, 6, 16) }],
            Participants = [new() { FullName = "Mariusz Tajny" }] };
        var p = TripImport.Prompt(t);
        Assert.Contains("lot LO573 2027-06-16", p);
        Assert.DoesNotContain("3987", p);
        Assert.DoesNotContain("Tajny", p);
        Assert.Contains("```json", p);
    }
}
