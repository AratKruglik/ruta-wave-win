using RutaWave.Music.Catalog;
using RutaWave.Presentation.Browse;
using RutaWave.Presentation.Components;
using RutaWave.Presentation.Navigation;
using RutaWave.Presentation.Tests.Localization;
using Xunit;

namespace RutaWave.Presentation.Tests.Browse;

public sealed class BrowsePageTests
{
    private static readonly DictionaryStrings Strings = DictionaryStrings.FromResw("en-US");

    public static TheoryData<BrowseSource, string, string> Pages => new()
    {
        { new BrowseSource.Home(null), "Couldn't load Home", "Your home page is empty" },
        { new BrowseSource.Charts("US"), "Couldn't load Charts", "No charts for this country" },
        { Target("FEmusic_explore"), "Couldn't load Explore", "Nothing to explore right now" },
        { Target("FEmusic_new_releases"), "Couldn't load New releases", "No new releases right now" },
        { Target("FEmusic_moods_and_genres"), "Couldn't load Moods & genres", "Nothing in this category yet" },
        { Target(BrowseRouting.MoodCategoryId), "Couldn't load this category", "Nothing in this category yet" },
        { Target("FEmusic_x"), "Couldn't load this page", "Nothing more here" },
    };

    private static BrowseSource Target(string id) => new BrowseSource.Target(new BrowseTarget(id));

    [Theory]
    [MemberData(nameof(Pages))]
    public void EachPageHasItsOwnTexts(BrowseSource source, string error, string empty)
    {
        Assert.Equal(error, Strings.GetString(source.ErrorTitleKey()));
        Assert.Equal(empty, Strings.GetString(source.EmptyKeys().TitleKey));
        Assert.NotEmpty(Strings.GetString(source.EmptyKeys().MessageKey));
    }

    [Fact]
    public void TheSkeletonHasTheShapeOfThePage()
    {
        BrowseSkeleton home = BrowseSkeleton.Of(new BrowseSource.Home(null));
        Assert.True(home.HasChips);
        Assert.Equal(3, home.Shelves.Count);
        Assert.Equal(ShelfKind.ExploreTiles, BrowseSkeleton.Of(Target("FEmusic_explore")).Shelves[0].Kind());
        Assert.All(BrowseSkeleton.Of(Target("FEmusic_moods_and_genres")).Shelves, shelf => Assert.Equal(ShelfKind.LinkGrid, shelf.Kind()));
        Assert.True(BrowseSkeleton.Of(new BrowseSource.Charts(null)).HasCountry);
        Assert.Equal(ShelfLayout.Grid, Assert.Single(BrowseSkeleton.Of(Target("FEmusic_x")).Shelves).Layout);
    }
}
