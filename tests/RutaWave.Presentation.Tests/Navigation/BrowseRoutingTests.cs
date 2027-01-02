using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Components;
using RutaWave.Presentation.Navigation;
using Xunit;

namespace RutaWave.Presentation.Tests.Navigation;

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
    public void ItemClicksPlayOrOpen()
    {
        Assert.Null(new MusicItem.TrackItem(new Track(VideoId.Create("v"), "T")).ToRoute());
        Assert.Null(new MusicItem.PlaylistItem(new Playlist("RDCLAK1", "Mix")).ToRoute());
        Assert.Equal(new Route.Playlist("VLPL1"), new MusicItem.PlaylistItem(new Playlist("VLPL1", "List")).ToRoute());
        Assert.Equal(new Route.Album("MPREb1"), new MusicItem.AlbumItem(new Album("MPREb1", "A")).ToRoute());
        Assert.Equal(new Route.Album("MPREb1", "p"), new MusicItem.AlbumItem(new Album("MPREb1", "A", Params: "p")).ToRoute());
        Assert.Equal(new Route.Artist("UC1"), new MusicItem.ArtistItem(new Artist("UC1", "N")).ToRoute());
    }

    [Fact]
    public void PodcastsOpenTheirPageAndEpisodesPlay()
    {
        Assert.Equal(new Route.Podcast("MPSPPLx"), new MusicItem.PodcastItem(new Podcast("MPSPPLx", "Show")).ToRoute());
        Assert.Null(Episode("e1").ToRoute());
        Assert.False(new Route.Podcast("MPSPPLx").RequiresAccount);
    }

    [Fact]
    public void TileShelfIsKeyedOnTargetsNotTitles()
    {
        Shelf tiles = new(null, ShelfLayout.Grid,
            [Link("FEmusic_new_releases", "Нові релізи"), Link("FEmusic_charts"), Link("FEmusic_moods_and_genres")]);
        Assert.Equal(ShelfKind.ExploreTiles, tiles.Kind());
        Shelf moods = new("Moods", ShelfLayout.Grid, [Link("FEmusic_moods_and_genres_category", "New releases")]);
        Assert.Equal(ShelfKind.LinkGrid, moods.Kind());
    }

    [Fact]
    public void ChannelEpisodeShelfDropsTheUncapturedMore()
    {
        Shelf shelf = new("Latest", ShelfLayout.Cards, [Episode("episode1")], More: new BrowseTarget("UCx", "p"));
        Assert.Null(shelf.HidingUncapturedMore().More);
        Assert.Equal(shelf.Items, shelf.HidingUncapturedMore().Items);
    }

    [Fact]
    public void OtherMoreTargetsAreKept()
    {
        BrowseTarget more = new("UCx", "p");
        Shelf albums = new("Albums", ShelfLayout.Cards, [new MusicItem.AlbumItem(new Album("MPREb1", "A"))], More: more);
        Assert.Equal(more, albums.HidingUncapturedMore().More);
        Shelf showPage = new("Latest", ShelfLayout.Cards, [Episode("episode1")], More: new BrowseTarget("MPSPx", "p"));
        Assert.NotNull(showPage.HidingUncapturedMore().More);
        Shelf noParams = new("Latest", ShelfLayout.Cards, [Episode("episode1")], More: new BrowseTarget("UCx"));
        Assert.NotNull(noParams.HidingUncapturedMore().More);
        Shelf empty = new("Latest", ShelfLayout.Cards, [], More: more);
        Assert.Equal(more, empty.HidingUncapturedMore().More);
    }

    [Fact]
    public void ShowAuthorLinkOpensTheChannelPage()
    {
        const string id = "UC3NDbeN0Jq_InNAhiJtvHcQ";
        Assert.Equal(new Route.Artist(id), new BrowseTarget(id).ToRoute());
    }

    private static MusicItem Link(string id, string title = "Localized") =>
        new MusicItem.LinkItem(new NavigationLink(title, new BrowseTarget(id)));

    private static MusicItem Episode(string id) => new MusicItem.EpisodeItem(new Episode(VideoId.Create(id), id));
}
