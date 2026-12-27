using RutaWave.InnerTube.Tests.Support;
using RutaWave.Music.Catalog;
using Xunit;

namespace RutaWave.InnerTube.Tests;

public sealed class ChartsParserTests
{
    private static ChartsPage ParseCharts() => ChartsParser.Parse(Fixture.Json("charts"));

    [Fact]
    public void CountriesJoinOptionsAndFormMutations()
    {
        ChartsPage page = ParseCharts();
        Assert.Equal(["ZZ", "AR", "DE", "US"], page.Countries.Select(c => c.Code));
        Assert.Equal("Global", page.Countries.FirstOrDefault(c => c.Code == "ZZ")?.Name);
        Assert.Equal("US", page.SelectedCountry);
    }

    [Fact]
    public void RankedArtistsCarryPositionAndTrend()
    {
        Shelf artists = Assert.Single(ParseCharts().Page.Shelves.Items, s => s.Title == "Top artists");
        Assert.Equal(ShelfLayout.Rows, artists.Layout);
        List<ChartRank> ranks = artists.Items
            .OfType<MusicItem.ArtistItem>()
            .Select(i => i.Value.Rank)
            .Where(r => r is not null)
            .Select(r => r!)
            .ToList();
        Assert.Equal(Enumerable.Range(1, ranks.Count), ranks.Select(r => r.Position));
        HashSet<ChartTrend> trends = ranks.Where(r => r.Trend.HasValue).Select(r => r.Trend!.Value).ToHashSet();
        Assert.Contains(ChartTrend.Neutral, trends);
        Assert.Contains(ChartTrend.Up, trends);
    }

    [Fact]
    public void PodcastShelfIsAShelfOfShowsAndTheCountrySelectorIsNot()
    {
        var shelves = ParseCharts().Page.Shelves.Items;
        Assert.Equal(["Video charts", "Genres", "Top artists", "Weekly top podcast shows"], shelves.Select(s => s.Title));
        Assert.All(shelves[^1].Items, item => Assert.IsType<MusicItem.PodcastItem>(item));
    }

    [Fact]
    public void PageWithoutFormDataHasNoCountries()
    {
        ChartsPage page = ChartsParser.Parse(Fixture.Json("explore"));
        Assert.Empty(page.Countries);
        Assert.Null(page.SelectedCountry);
    }
}
