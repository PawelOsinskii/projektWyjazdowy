using Domain;
using Xunit;

public class TripThemeTests
{
    [Theory]
    [InlineData("Belgrad – Mistrzostwa Europy U21 2027", TripTheme.Stadium)]
    [InlineData("Madonna di Campiglio 2027", TripTheme.Mountains)]
    [InlineData("Narty – Austria", TripTheme.Mountains)]
    [InlineData("Wyspy Owcze", TripTheme.Islands)]
    [InlineData("Mazury z rodziną", TripTheme.Lake)]
    [InlineData("Wakacje w Chorwacji", TripTheme.Beach)]
    [InlineData("Madryt 2027", TripTheme.City)]
    [InlineData("Wycieczka polska – Helsinki", TripTheme.City)]   // „ski” i „hel” tylko na początku słowa
    public void Detects_theme_from_name(string name, TripTheme expected) =>
        Assert.Equal(expected, TripThemes.Detect(new Trip { Name = name }));

    [Fact]
    public void Falls_back_to_plan_items_and_hotels()
    {
        var t = new Trip { Name = "Madryt 2027", PlanItems = [new() { Title = "Mecz Atlético – Real" }] };
        Assert.Equal(TripTheme.Stadium, TripThemes.Detect(t));
    }

    [Fact]
    public void Name_wins_over_plan()
    {
        var t = new Trip { Name = "Wyspy Owcze", PlanItems = [new() { Title = "Mecz Wyspy Owcze – Polska" }] };
        Assert.Equal(TripTheme.Islands, TripThemes.Detect(t));
    }

    [Fact]
    public void Manual_choice_overrides_detection()
    {
        var t = new Trip { Name = "Narty", Theme = TripTheme.Beach };
        Assert.Equal(TripTheme.Beach, TripThemes.For(t));
    }

    [Fact]
    public void Words_match_whole_text_without_polish_letters() =>
        Assert.Equal(TripTheme.Mountains, TripThemes.Detect(new Trip { Name = "W GÓRY!" }));
}
