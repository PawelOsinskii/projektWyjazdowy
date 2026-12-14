using Domain;
using Xunit;

public class WikiTests
{
    [Fact]
    public void Prefers_polish_then_english_then_osm_article()
    {
        Assert.Equal(new WikiArticle("pl", "Arena w Weronie"),
            Wiki.Pick(new Dictionary<string, string> { ["en"] = "Verona Arena", ["pl"] = "Arena w Weronie" }, "it:Arena di Verona"));
        Assert.Equal(new WikiArticle("en", "Verona Arena"), Wiki.Pick(new Dictionary<string, string> { ["en"] = "Verona Arena" }, "it:Arena di Verona"));
        Assert.Equal(new WikiArticle("it", "Arena di Verona"), Wiki.Pick(new Dictionary<string, string>(), "it:Arena di Verona"));
        Assert.Null(Wiki.Pick(new Dictionary<string, string>(), null));
    }

    [Theory]
    [InlineData("it:Arena di Verona", "it", "Arena di Verona")]
    [InlineData("zh-yue:x", "zh-yue", "x")]
    [InlineData("Arena", null, null)]
    [InlineData("i:x", null, null)]
    [InlineData("https://x", null, null)]
    public void Parses_osm_tag(string tag, string? lang, string? title) =>
        Assert.Equal(lang is null ? null : new WikiArticle(lang, title!), Wiki.Parse(tag));

    [Fact]
    public void Description_polish_first()
    {
        Assert.Equal("muzeum w Weronie", Wiki.Description(new Dictionary<string, string> { ["en"] = "museum", ["pl"] = "muzeum w Weronie" }));
        Assert.Null(Wiki.Description(new Dictionary<string, string> { ["de"] = "Museum" }));
    }

    [Fact]
    public void Url_and_ids()
    {
        Assert.Equal("https://pl.wikipedia.org/wiki/Arena_w_Weronie", new WikiArticle("pl", "Arena w Weronie").Url);
        Assert.True(Wiki.IsWikidataId("Q641556"));
        Assert.False(Wiki.IsWikidataId("Q"));
        Assert.False(Wiki.IsWikidataId("P31"));
    }

    [Fact]
    public void Shorten_cuts_on_sentence()
    {
        var text = string.Join(" ", Enumerable.Repeat("Zdanie numer jeden jest tutaj.", 40));
        var s = Wiki.Shorten(text, 100);
        Assert.True(s.Length <= 100);
        Assert.EndsWith(".", s);
    }
}
