using Domain;
using Xunit;

public class PackingTests
{
    [Fact]
    public void Suggestions_depend_on_theme_and_flights_and_skip_existing()
    {
        var t = new Trip { Name = "Mecz w Belgradzie", PackingText = "szalik i koszulka\nLeki" };
        var s = Packing.Suggestions(t);
        Assert.Contains("Bilet na mecz (w telefonie)", s);
        Assert.DoesNotContain("Szalik i koszulka", s);
        Assert.DoesNotContain("Leki", s);
        Assert.DoesNotContain("Płyny do 100 ml w przezroczystej torebce", s);
        t.Flights = [new Flight { Number = "LO 573", DepartureDate = new(2027, 6, 16) }];
        Assert.Contains("Płyny do 100 ml w przezroczystej torebce", Packing.Suggestions(t));
        Assert.Contains("Gogle i kask", Packing.Suggestions(new Trip { Name = "Narty Madonna" }));
        Assert.Equal(["szalik i koszulka", "Leki"], Packing.Items(t));
    }
}
