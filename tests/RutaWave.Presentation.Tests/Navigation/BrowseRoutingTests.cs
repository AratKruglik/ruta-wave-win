using RutaWave.Music.Catalog;
using RutaWave.Presentation.Navigation;
using Xunit;

namespace RutaWave.Presentation.Tests.Navigation;

/// <summary>The cases of the macOS <c>BrowseRoutingTests</c> that map a target to a route; the item and shelf cases belong to the browse screens.</summary>
public sealed class BrowseRoutingTests
{
    public static TheoryData<BrowseTarget, Route> Targets => new()
    {
        { new("FEmusic_new_releases"), new Route.Explore(new ExploreRoute.NewReleases()) },
        { new("FEmusic_charts"), new Route.Explore(new ExploreRoute.Charts()) },
        { new("FEmusic_moods_and_genres"), new Route.Explore(new ExploreRoute.Moods()) },
        { new("FEmusic_moods_and_genres_category", "p"), new Route.Explore(new ExploreRoute.Mood("p")) },
        { new("VLPL1"), new Route.Playlist("VLPL1") },
        { new("MPREb_x"), new Route.Album("MPREb_x") },
        { new("MPREb_x", "p"), new Route.Album("MPREb_x", "p") },
        { new("MPSPPLx"), new Route.Podcast("MPSPPLx") },
        { new("UCx"), new Route.Artist("UCx") },
        { new("UCx", "p"), new Route.More("UCx", "p") },
        { new("VLOLAK1", "ggMCCAI="), new Route.Playlist("VLOLAK1") },
        { new("FEmusic_new_releases_videos"), new Route.More("FEmusic_new_releases_videos", null) },
        { new("FEmusic_moods_and_genres_category"), new Route.More("FEmusic_moods_and_genres_category", null) },
        { new("FEmusic_x", "q"), new Route.More("FEmusic_x", "q") },
    };

    [Theory]
    [MemberData(nameof(Targets))]
    public void TargetMapsToRoute(BrowseTarget target, Route route) => Assert.Equal(route, target.ToRoute());

    [Fact]
    public void ShowAuthorLinkOpensTheChannelPage()
    {
        const string id = "UC3NDbeN0Jq_InNAhiJtvHcQ";
        Assert.Equal(new Route.Artist(id), new BrowseTarget(id).ToRoute());
    }

    [Fact]
    public void APodcastPageNeedsNoAccount() => Assert.False(new Route.Podcast("MPSPPLx").RequiresAccount);
}
