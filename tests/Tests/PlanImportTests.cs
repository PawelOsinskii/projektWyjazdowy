using Domain;
using Xunit;

public class PlanImportTests
{
    static readonly DateOnly Fri = new(2027, 2, 19), Sat = new(2027, 2, 20);

    static Trip Madrid() => new()
    {
        Name = "Madryt", StartDate = Fri, EndDate = Sat, PlannedPayers = 2,
        Costs = [new() { Name = "Airbnb", Amount = 1244 }],
        Participants = [new() { FullName = "Jan Tajny", AmountDue = 777 }],
        Flights = [new() { Number = "FR 1063", FromCode = "WMI", ToCode = "MAD", ToCity = "Madryt", DepartureDate = Fri, DepartureTime = new(16, 25) }],
        Hotels = [new() { Name = "Mieszkanie", Address = "Calle de los Estudios 7", City = "Madryt", CheckIn = Fri, CheckOut = Sat,
            Latitude = 40.41179, Longitude = -3.70724 }],
        PlanItems = [new() { Title = "Prado", Date = Sat, Time = new(10, 0) }, new() { Title = "Teatro Real" }],
    };

    const string Answer = """
        Oto propozycja planu – sobota intensywna, piątek luźno.

        ```json
        {
          "days": [
            { "date": "2027-02-20", "items": [
              { "time": "9:30", "title": "Puerta del Sol", "kind": "sightseeing", "durationMinutes": 30, "place": "Puerta del Sol", "address": "28013 Madrid" },
              { "time": "13:00", "title": "Obiad", "kind": "food", "place": "Mercado de San Miguel", "link": "javascript:alert(1)" },
              { "time": "25:99", "title": "Zła godzina", "kind": "dziwny" },
              { "title": "" }
            ]},
            { "date": "2027-03-01", "items": [ { "title": "Poza wyjazdem" } ] },
            { "date": "jutro", "items": [ { "title": "Bez daty" } ] }
          ],
          "ideas": [ { "title": "Casa de Campo", "kind": "activity", "description": "Kolejka linowa" } ],
        }
        ```
        Miłego wyjazdu!
        """;

    [Fact]
    public void Prompt_has_days_flights_hotels_plan_and_wishes_but_no_names_or_money()
    {
        var p = PlanImport.Prompt(Madrid(), "z dzieckiem 5 lat");
        Assert.Contains("dzień 2 = sb 20.02 (2027-02-20)", p);
        Assert.Contains("FR 1063", p);
        Assert.Contains("Mieszkanie, od 2027-02-19 do 2027-02-20 – Calle de los Estudios 7, Madryt", p);
        Assert.Contains("sb 20.02: 10:00 Prado", p);
        Assert.Contains("Pomysły (jeszcze bez dnia): Teatro Real", p);
        Assert.Contains("z dzieckiem 5 lat", p);
        Assert.Contains("\"days\"", p);
        foreach (var forbidden in new[] { "Jan Tajny", "1244", "777", "zł" }) Assert.DoesNotContain(forbidden, p);
    }

    [Fact]
    public void Parse_reads_json_from_answer_with_text_and_fixes_bad_fields()
    {
        var r = PlanImport.Parse(Madrid(), Answer);
        Assert.Equal(["Puerta del Sol", "Obiad", "Zła godzina", "Poza wyjazdem", "Casa de Campo"], r.Items.Select(i => i.Title));

        var sol = r.Items[0];
        Assert.Equal((Sat, new TimeOnly(9, 30), PlanItemKind.Sightseeing, 30, "Puerta del Sol", "28013 Madrid"),
            (sol.Date!.Value, sol.Time!.Value, sol.Kind, sol.DurationMinutes!.Value, sol.PlaceName, sol.Address));
        Assert.Null(r.Items[1].Link);                          // tylko http(s)
        Assert.Null(r.Items[2].Time);                          // zła godzina → bez godziny
        Assert.Equal(PlanItemKind.Other, r.Items[2].Kind);     // nieznany rodzaj → Inne
        Assert.Null(r.Items[3].Date);                          // poza wyjazdem → do zaplanowania
        Assert.Null(r.Items[4].Date);
        Assert.Equal(PlanItemKind.Activity, r.Items[4].Kind);

        Assert.Contains(r.Warnings, w => w.Contains("25:99"));
        Assert.Contains(r.Warnings, w => w.Contains("bez nazwy"));
        Assert.Contains(r.Warnings, w => w.Contains("01.03.2027"));
        Assert.Contains(r.Warnings, w => w.Contains("„jutro”"));
    }

    [Theory]
    [InlineData("bla bla bez planu")]
    [InlineData("```json\n{ \"days\": [ \n```")]
    [InlineData("")]
    public void Parse_explains_when_there_is_no_valid_plan(string text)
    {
        var r = PlanImport.Parse(Madrid(), text);
        Assert.Empty(r.Items);
        Assert.Single(r.Warnings);
    }

    [Fact]
    public void Parse_accepts_plain_json_without_fence_and_bare_array_of_ideas()
    {
        Assert.Equal("Sol", PlanImport.Parse(Madrid(), "{\"days\":[{\"date\":\"2027-02-19\",\"items\":[{\"title\":\"Sol\"}]}]}").Items.Single().Title);
        Assert.Null(PlanImport.Parse(Madrid(), "[{\"title\":\"Pomysł\"}]").Items.Single().Date);
    }

    [Fact]
    public void Apply_adds_in_time_order_with_pins_or_replaces_whole_plan()
    {
        var t = Madrid();
        var items = PlanImport.Parse(t, Answer).Items;
        var pins = items.Select((_, n) => n == 0 ? ((double, double)?)(40.4169, -3.7039) : null).ToList();

        PlanImport.Apply(t, items, replace: false, pins);
        Assert.Equal(["Puerta del Sol", "Prado", "Obiad", "Zła godzina"], Itinerary.ItemsOn(t, Sat).Select(i => i.Title));
        Assert.Equal(40.4169, t.PlanItems.Single(i => i.Title == "Puerta del Sol").Latitude);
        Assert.Equal(7, t.PlanItems.Count);

        var t2 = Madrid();
        PlanImport.Apply(t2, items, replace: true);
        Assert.DoesNotContain(t2.PlanItems, i => i.Title is "Prado" or "Teatro Real");
        Assert.Equal(5, t2.PlanItems.Count);
    }

    [Fact]
    public void Pin_query_uses_address_or_city_of_the_day_hotel()
    {
        ImportedItem I(string place, string address) => new(Sat, null, "x", PlanItemKind.Other, null, place, address, "", null);
        var t = Madrid();
        Assert.Equal("Museo del Prado, Paseo del Prado, Madrid", PlanImport.PinQuery(t, I("Museo del Prado", "Paseo del Prado, Madrid")));
        Assert.Equal("Puerta del Sol, Madryt", PlanImport.PinQuery(t, I("Puerta del Sol", "")));
        Assert.Equal("Madryt Atocha", PlanImport.PinQuery(t, I("Madryt Atocha", "")));
        Assert.Null(PlanImport.PinQuery(t, I("", "")));
    }

    [Fact]
    public void Pin_is_plausible_only_near_the_trip()
    {
        var t = Madrid();
        Assert.True(PlanImport.PlausiblePin(t, 40.0, -4.0));       // Toledo – ok. 70 km
        Assert.False(PlanImport.PlausiblePin(t, 41.39, 2.17));     // Barcelona
        Assert.True(PlanImport.PlausiblePin(new Trip(), 41.39, 2.17));  // bez punktów odniesienia
    }
}
