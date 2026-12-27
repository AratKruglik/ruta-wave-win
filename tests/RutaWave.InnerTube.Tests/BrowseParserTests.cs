using System.Text.Json.Nodes;
using RutaWave.InnerTube.Tests.Support;
using RutaWave.Music.Catalog;
using Xunit;

namespace RutaWave.InnerTube.Tests;

public sealed class BrowseParserTests
{
    private static BrowsePage ParsePage(string name) => BrowseParser.Parse(Fixture.Json(name));

    private static Shelf FindShelf(BrowsePage page, string title) =>
        Assert.Single(page.Shelves.Items, s => s.Title == title);

    [Fact]
    public void HomeHasChipsShelvesAndContinuation()
    {
        BrowsePage home = ParsePage("home");
        Assert.Null(home.About);
        Assert.Equal(10, home.Chips.Count);
        Assert.All(home.Chips, chip =>
        {
            Assert.Equal("FEmusic_home", chip.Target?.BrowseId);
            Assert.NotNull(chip.Target?.Params);
            Assert.False(string.IsNullOrEmpty(chip.Title));
        });
        Assert.Equal(["Morning boost", "It's autumn"], home.Shelves.Items.Select(s => s.Title));
        Assert.All(home.Shelves.Items, s =>
        {
            Assert.Equal(ShelfLayout.Cards, s.Layout);
            Assert.NotEmpty(s.Items);
        });
        Assert.Equal("PLACEHOLDER_CONTINUATION_1", home.Shelves.Continuation);
    }

    [Fact]
    public void HomeMixCardPlaysThroughItsOverlay()
    {
        Shelf mix = FindShelf(ParsePage("home"), "It's autumn");
        MusicItem.PlaylistItem item = Assert.IsType<MusicItem.PlaylistItem>(mix.Items[0]);
        Assert.StartsWith("RDCLAK", item.Value.PlayTarget?.PlaylistId?.RawValue, StringComparison.Ordinal);
        Assert.Null(item.Value.PlayTarget?.VideoId);
    }

    [Fact]
    public void NewReleaseAlbumsCarryAPlaylistPlayTarget()
    {
        List<Album> albums = ParsePage("new-releases").Shelves.Items
            .SelectMany(s => s.Items)
            .OfType<MusicItem.AlbumItem>()
            .Select(i => i.Value)
            .ToList();
        Assert.NotEmpty(albums);
        Assert.All(albums, album => Assert.StartsWith("OLAK5uy", album.PlayTarget?.PlaylistId?.RawValue, StringComparison.Ordinal));
    }

    [Fact]
    public void MoodLinksCarryStripeColors()
    {
        Shelf moods = FindShelf(ParsePage("explore"), "Moods & genres");
        List<uint?> colors = moods.Items.OfType<MusicItem.LinkItem>().Select(i => i.Value.StripeColor).ToList();
        Assert.Equal(moods.Items.Count, colors.Count);
        Assert.Equal(4288988671u, colors[0]);
    }

    [Fact]
    public void HomeShelfSubtitleAndStrapline()
    {
        Shelf autumn = FindShelf(ParsePage("home"), "It's autumn");
        Assert.Equal("SWEATER WEATHER", autumn.Strapline);
        MusicItem.PlaylistItem item = Assert.IsType<MusicItem.PlaylistItem>(autumn.Items[0]);
        Assert.StartsWith("VL", item.Value.BrowseId, StringComparison.Ordinal);
        Assert.Equal("yt3.googleusercontent.com", item.Value.ThumbnailUrl?.Host);
    }

    [Fact]
    public void TastebuilderShelfIsSkipped()
    {
        JsonNode raw = Fixture.Json("home");
        List<string> kinds = (raw.SectionList().Get("contents")?.AsArray() ?? [])
            .Select(n => n?.AsObject()?.Select(kv => kv.Key).FirstOrDefault())
            .Where(k => k is not null)
            .Select(k => k!)
            .ToList();
        Assert.Contains("musicTastebuilderShelfRenderer", kinds);
        Assert.Equal(kinds.Count - 1, ParsePage("home").Shelves.Items.Count);
    }

    [Fact]
    public void SignedInHomeShelvesWithStraplineAndSelectedChip()
    {
        BrowsePage home = ParsePage("home-signed-in");
        Assert.Equal(["Relax", "Workout"], home.Chips.Select(c => c.Title));
        Assert.Equal([false, true], home.Chips.Select(c => c.IsSelected));

        Shelf listenAgain = FindShelf(home, "Listen again");
        Assert.Equal("Placeholder Name", listenAgain.Strapline);
        Assert.Equal(3, listenAgain.Items.Count);
        MusicItem.PlaylistItem liked = Assert.IsType<MusicItem.PlaylistItem>(listenAgain.Items[^1]);
        Assert.Equal("VLLM", liked.Value.BrowseId);
        Assert.Equal(new Uri("https://www.gstatic.com/placeholder/liked-music-576.png"), liked.Value.ThumbnailUrl);

        Shelf mixed = FindShelf(home, "Mixed for you");
        Assert.Equal(new BrowseTarget("FEmusic_mixed_for_you"), mixed.More);
        Assert.Equal(2, mixed.Items.Count);
        Assert.Equal(
            new MusicItem.PlaylistItem(new Playlist(
                "RDPLACEHOLDERMIX0001",
                "Placeholder Mix",
                "Placeholder Artist",
                new Uri("https://lh3.googleusercontent.com/placeholder-mix=w226-h226"),
                new WatchTarget(PlaylistId: RutaWave.Music.SharedKernel.PlaylistId.Create("RDPLACEHOLDERMIX0001"), Params: "wAEB"))),
            mixed.Items[0]);
        MusicItem.PlaylistItem supermix = Assert.IsType<MusicItem.PlaylistItem>(mixed.Items[^1]);
        Assert.Equal(new Uri("https://www.gstatic.com/placeholder/supermix=w226-h226"), supermix.Value.ThumbnailUrl);
    }

    [Fact]
    public void HomeContinuationPageParsesWithoutChips()
    {
        BrowsePage next = ParsePage("home-continuation");
        Assert.Empty(next.Chips);
        Assert.Equal(3, next.Shelves.Items.Count);
        Assert.Equal("PLACEHOLDER_CONTINUATION_1", next.Shelves.Continuation);
        Shelf releases = FindShelf(next, "New releases");
        Assert.Equal("FEmusic_new_releases_albums", releases.More?.BrowseId);
        Assert.NotNull(releases.More?.Params);
    }

    [Fact]
    public void ExploreHasTilesAndMixedShelves()
    {
        BrowsePage explore = ParsePage("explore");
        Shelf tiles = explore.Shelves.Items[0];
        Assert.Equal(ShelfLayout.Grid, tiles.Layout);
        Assert.Equal(
            ["FEmusic_new_releases", "FEmusic_charts", "FEmusic_moods_and_genres"],
            tiles.Items.OfType<MusicItem.LinkItem>().Select(i => i.Value.Target.BrowseId));

        Shelf moods = FindShelf(explore, "Moods & genres");
        Assert.All(moods.Items, item =>
        {
            MusicItem.LinkItem link = Assert.IsType<MusicItem.LinkItem>(item);
            Assert.Equal("FEmusic_moods_and_genres_category", link.Value.Target.BrowseId);
            Assert.NotNull(link.Value.Target.Params);
        });

        Shelf trending = FindShelf(explore, "Trending");
        Assert.Equal(ShelfLayout.Rows, trending.Layout);
        Assert.StartsWith("VL", trending.More?.BrowseId, StringComparison.Ordinal);
        Track first = Assert.IsType<MusicItem.TrackItem>(trending.Items[0]).Value;
        Assert.Equal(new ChartRank(1, null), first.Rank);
        Assert.Equal(["DNK"], first.Artists.Select(a => a.Name));
        Assert.Equal("MPREb_I7uEyV5AvQL", first.Album?.BrowseId);

        Shelf videos = FindShelf(explore, "New music videos");
        Assert.Equal(new BrowseTarget("FEmusic_new_releases_videos"), videos.More);
        Assert.All(videos.Items, item =>
        {
            bool valid = item switch
            {
                MusicItem.TrackItem t => t.Value.IsVideo,
                MusicItem.EpisodeItem => true,
                _ => false,
            };
            Assert.True(valid);
        });
        Assert.Contains(videos.Items, item => item is MusicItem.EpisodeItem);
    }

    [Fact]
    public void NewReleasesHasTitleGridAndCarousels()
    {
        BrowsePage releases = ParsePage("new-releases");
        Assert.Equal("New releases", releases.Title);
        Assert.Equal([ShelfLayout.Grid, ShelfLayout.Cards, ShelfLayout.Cards], releases.Shelves.Items.Select(s => s.Layout));
    }

    [Fact]
    public void MoodsAndGenresGridsHaveTitles()
    {
        BrowsePage moods = ParsePage("moods-and-genres");
        Assert.Equal("Moods & genres", moods.Title);
        Assert.Equal(["Moods & moments", "Genres"], moods.Shelves.Items.Select(s => s.Title));
        Assert.All(moods.Shelves.Items, s =>
        {
            Assert.Equal(ShelfLayout.Grid, s.Layout);
            Assert.Null(s.More);
        });
    }

    [Fact]
    public void MoodCategoryHasTitleAndMoreTargetsWithParams()
    {
        BrowsePage category = ParsePage("mood-category");
        Assert.Equal("Chill", category.Title);
        Assert.All(category.Shelves.Items, s =>
        {
            Assert.Equal("FEmusic_moods_and_genres_category", s.More?.BrowseId);
            Assert.NotNull(s.More?.Params);
        });
    }

    [Fact]
    public void MorePageIsASingleGrid()
    {
        BrowsePage more = ParsePage("more-albums");
        Assert.Equal("Albums & singles", more.Title);
        Assert.Single(more.Shelves.Items);
        Assert.Equal(ShelfLayout.Grid, more.Shelves.Items[0].Layout);
        Assert.All(more.Shelves.Items[0].Items, item => Assert.IsType<MusicItem.AlbumItem>(item));
    }

    [Fact]
    public void UnknownShelfInjectedIntoARealPageKeepsTheRestAndLogsRendererName()
    {
        JsonNode root = Fixture.Json("explore");
        JsonNode? list = root.SectionList();
        Assert.NotNull(list);
        JsonArray contents = list["contents"]!.AsArray();
        contents.Insert(0, JsonNode.Parse("""{"futureShelfRenderer":{"contents":["x"]}}"""));
        contents.Add(JsonNode.Parse("""{"futureShelfRenderer":{"contents":["x"]}}"""));

        List<string> logged = [];
        using IDisposable _ = Blocks.CaptureLog(logged.Add);
        BrowsePage parsed = BrowseParser.Parse(root);

        Assert.Equal(ParsePage("explore").Shelves.Items, parsed.Shelves.Items);
        Assert.Contains(logged, line => line.Contains("futureShelfRenderer", StringComparison.Ordinal));
    }

    [Fact]
    public void ResponseWithoutSectionListThrows()
    {
        InnerTubeException ex = Assert.Throws<InnerTubeException>(() => BrowseParser.Parse(Fixture.Json("suggestions")));
        Assert.Equal(InnerTubeErrorKind.UnexpectedResponse, ex.Kind);
    }
}
