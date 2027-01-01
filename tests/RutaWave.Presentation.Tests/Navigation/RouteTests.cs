using System.Reflection;
using RutaWave.Presentation.Localization;
using RutaWave.Presentation.Navigation;
using RutaWave.Presentation.Tests.Localization;
using Xunit;

namespace RutaWave.Presentation.Tests.Navigation;

public sealed class RouteTests
{
    public static TheoryData<Route, string, bool> Routes => new()
    {
        { new Route.Explore(new ExploreRoute.NewReleases()), "New releases", false },
        { new Route.Explore(new ExploreRoute.Charts()), "Charts", false },
        { new Route.Explore(new ExploreRoute.Moods()), "Moods & genres", false },
        { new Route.Explore(new ExploreRoute.Mood("p")), "Moods & genres", false },
        { new Route.Library("songs"), "Library", true },
        { new Route.Search("q", null), "Search", true },
        { new Route.Album("a"), "Album", false },
        { new Route.Artist("a"), "Artist", false },
        { new Route.Playlist("a"), "Playlist", true },
        { new Route.Podcast("a"), "Podcast", false },
        { new Route.More("a", null), "More", true },
        { new Route.History(), "History", true },
    };

    [Theory]
    [MemberData(nameof(Routes))]
    public void EveryRouteHasItsTitleAndAccountRule(Route route, string title, bool requiresAccount)
    {
        Assert.Equal(title, DictionaryStrings.FromResw("en-US").GetString(route.TitleKey));
        Assert.Equal(requiresAccount, route.RequiresAccount);
    }

    [Theory]
    [InlineData(SidebarSection.Home, "Home", '1', false)]
    [InlineData(SidebarSection.Explore, "Explore", '2', false)]
    [InlineData(SidebarSection.Library, "Library", '3', true)]
    [InlineData(SidebarSection.Podcasts, "Podcasts", '4', true)]
    public void EverySectionHasItsTitleDigitAndAccountRule(SidebarSection section, string title, char digit, bool requiresAccount)
    {
        Assert.Equal(title, DictionaryStrings.FromResw("en-US").GetString(section.TitleKey()));
        Assert.Equal(digit, section.ShortcutDigit());
        Assert.Equal(requiresAccount, section.RequiresAccount());
    }

    [Fact]
    public void TheRouteTableAboveIsComplete()
    {
        IEnumerable<Type> tested = Routes.Select(row => row.Data.Item1.GetType()).Distinct();
        IEnumerable<Type> all = typeof(Route).GetNestedTypes(BindingFlags.Public).Where(t => t.IsSubclassOf(typeof(Route)));
        Assert.Equal(all.Select(t => t.Name).Order(), tested.Select(t => t.Name).Order());
    }
}
