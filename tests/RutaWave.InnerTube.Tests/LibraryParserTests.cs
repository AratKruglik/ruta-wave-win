using System.Text;
using System.Text.Json.Nodes;
using RutaWave.InnerTube.Tests.Support;
using RutaWave.Music.Catalog;
using RutaWave.Music.Library;
using Xunit;

namespace RutaWave.InnerTube.Tests;

public sealed class LibraryParserTests
{
    private static readonly BrowseTarget PodcastsTarget = new("FEmusic_library_non_music_audio_list");

    private static LibraryPage ParseLibrary(string name) => LibraryParser.Parse(Fixture.Json(name));

    private static string Kind(MusicItem item) => item switch
    {
        MusicItem.TrackItem => "song",
        MusicItem.AlbumItem => "album",
        MusicItem.ArtistItem => "artist",
        MusicItem.PlaylistItem => "playlist",
        MusicItem.LinkItem => "link",
        MusicItem.PodcastItem => "podcast",
        MusicItem.EpisodeItem => "episode",
        _ => "unknown",
    };

    [Theory]
    [InlineData("library-playlists", "playlist", true)]
    [InlineData("library-songs", "song", true)]
    [InlineData("library-albums", "album", false)]
    [InlineData("library-artists", "artist", false)]
    [InlineData("library-subscriptions", "artist", false)]
    public void EverySectionParsesItsKind(string name, string kind, bool hasContinuation)
    {
        LibraryPage page = ParseLibrary(name);
        Assert.NotEmpty(page.Items.Items);
        Assert.Contains(page.Items.Items, item => Kind(item) == kind);
        Assert.Equal(hasContinuation, page.Items.Continuation is not null);
    }

    [Fact]
    public void PlaylistsDropTheNewPlaylistCardAndKeepLikedMusic()
    {
        var items = ParseLibrary("library-playlists").Items.Items;
        List<string> ids = items.OfType<MusicItem.PlaylistItem>().Select(i => i.Value.BrowseId).ToList();
        Assert.Equal(2, ids.Count);
        Assert.Equal(BrowseTarget.LikedMusic.BrowseId, ids[0]);
    }

    [Fact]
    public void ASectionPageOffersOnlyItsOwnChipAndItsServerOrders()
    {
        LibraryPage page = ParseLibrary("library-playlists");
        Assert.Equal(["Playlists"], page.Sections.Select(c => c.Title));
        Assert.Equal([BrowseTarget.LikedPlaylists], page.Sections.Select(c => c.Target));
        Assert.Equal(["Recently saved", "A to Z", "Z to A"], page.SortOptions.Select(s => s.Title));
        Assert.Equal([true, false, false], page.SortOptions.Select(s => s.IsSelected));
        Assert.Equal(["PLACEHOLDER_SORT_0", "PLACEHOLDER_SORT_1", "PLACEHOLDER_SORT_2"], page.SortOptions.Select(s => s.Continuation));
    }

    [Fact]
    public void TheLandingPageListsEverySectionButProfiles()
    {
        LibraryPage page = ParseLibrary("library-landing");
        Assert.Equal(["Playlists", "Podcasts", "Songs", "Albums", "Artists"], page.Sections.Select(c => c.Title));
        Assert.Equal(
            [BrowseTarget.LikedPlaylists, PodcastsTarget, BrowseTarget.LikedSongs, BrowseTarget.LikedAlbums, BrowseTarget.LibraryArtists],
            page.Sections.Select(c => c.Target));
    }

    [Fact]
    public void PodcastsSectionListsSavedShows()
    {
        LibraryPage page = ParseLibrary("library-podcasts");
        Assert.Equal(["Подкасти", "Канали"], page.Sections.Select(c => c.Title));
        Assert.Equal([PodcastsTarget, BrowseTarget.PodcastChannels], page.Sections.Select(c => c.Target));
        Assert.Equal(["podcast", "podcast"], page.Items.Items.Select(Kind));
        Assert.Equal(
            ["MPSPPLwj_3ikgO3CJ2h89RxKvgGBo2g7L6RULh", "MPSPPLwj_3ikgO3CK7mV-cgtj7AXkkFFp3wDl9"],
            page.Items.Items.OfType<MusicItem.PodcastItem>().Select(i => i.Value.BrowseId));
        Assert.Null(page.Items.Continuation);
        Assert.Equal(3, page.SortOptions.Count);
    }

    [Fact]
    public void PodcastChannelsListsChannelRows()
    {
        Page<Artist> page = LibraryParser.ParsePodcastChannels(Fixture.Json("library-podcast-channels"));
        Artist channel = Assert.Single(page.Items);
        Assert.Equal("fwdays", channel.Name);
        Assert.StartsWith("28,9", channel.Subtitle, StringComparison.Ordinal);
        Assert.EndsWith("підписників", channel.Subtitle, StringComparison.Ordinal);
        Assert.Equal("UC3NDbeN0Jq_InNAhiJtvHcQ", channel.BrowseId);
        Assert.NotNull(channel.ThumbnailUrl);
        Assert.Null(channel.IsSubscribed);
        Assert.Null(channel.ChannelId);
        Assert.StartsWith("PLACEHOLDER_CONTINUATION_", page.Continuation, StringComparison.Ordinal);
    }

    [Fact]
    public void PodcastChannelsContinuationIsAShelfContinuation()
    {
        Page<Artist> page = LibraryParser.ParsePodcastChannelsContinuation(Fixture.Json("library-podcast-channels-continuation"));
        Assert.Equal(["DOU"], page.Items.Select(a => a.Name));
        Assert.Equal(["UC6If-LcFxUDJhgL9dmB8oMA"], page.Items.Select(a => a.BrowseId));
        Assert.Null(page.Continuation);
        InnerTubeException ex = Assert.Throws<InnerTubeException>(
            () => LibraryParser.ParsePodcastChannelsContinuation(Fixture.Json("playlist-continuation")));
        Assert.Equal(InnerTubeErrorKind.UnexpectedResponse, ex.Kind);
    }

    [Fact]
    public void PodcastChannelsWithoutAShelfIsEmpty()
    {
        JsonNode json = InnerTubeJson.ParseResponse(
            Encoding.UTF8.GetBytes("""{"contents":{"singleColumnBrowseResultsRenderer":{"tabs":[{"tabRenderer":{"content":{"sectionListRenderer":{"contents":[]}}}}]}}}"""));
        Page<Artist> page = LibraryParser.ParsePodcastChannels(json);
        Assert.Empty(page.Items);
        Assert.Null(page.Continuation);
    }

    [Fact]
    public void NewEpisodesAutoPlaylistIsNotALibraryItem()
    {
        static string Card(string id) =>
            "{\"musicTwoRowItemRenderer\":{\"navigationEndpoint\":{\"browseEndpoint\":{\"browseId\":\"" + id + "\",\"browseEndpointContextSupportedConfigs\":{\"browseEndpointContextMusicConfig\":{\"pageType\":\"MUSIC_PAGE_TYPE_PLAYLIST\"}}}},\"title\":{\"runs\":[{\"text\":\"T\"}]}}}";

        string raw = "{\"continuationContents\":{\"gridContinuation\":{\"items\":[" + Card("VLRDPN") + "," + Card("VLPLabc") + "]}}}";
        Page<MusicItem> page = LibraryParser.ParseContinuation(InnerTubeJson.ParseResponse(Encoding.UTF8.GetBytes(raw)));
        Assert.Equal(["VLPLabc"], page.Items.OfType<MusicItem.PlaylistItem>().Select(i => i.Value.BrowseId));
    }

    [Fact]
    public void LikedSongsNeverHoldAnEpisode()
    {
        const string episode = """{"musicResponsiveListItemRenderer":{"flexColumns":[{"musicResponsiveListItemFlexColumnRenderer":{"text":{"runs":[{"text":"Ep"}]}}}],"overlay":{"musicItemThumbnailOverlayRenderer":{"content":{"musicPlayButtonRenderer":{"playNavigationEndpoint":{"watchEndpoint":{"videoId":"ep","watchEndpointMusicSupportedConfigs":{"watchEndpointMusicConfig":{"musicVideoType":"MUSIC_VIDEO_TYPE_PODCAST_EPISODE"}}}}}}}}}}""";
        string raw = "{\"continuationContents\":{\"musicShelfContinuation\":{\"contents\":[" + episode + "]}}}";
        Assert.Empty(LibraryParser.ParseContinuation(InnerTubeJson.ParseResponse(Encoding.UTF8.GetBytes(raw))).Items);
    }

    [Fact]
    public void ArtistsOfferSubscriptionsAndOpenThePublicArtistPage()
    {
        LibraryPage page = ParseLibrary("library-artists");
        Assert.Equal([BrowseTarget.LibraryArtists, BrowseTarget.LibrarySubscriptions], page.Sections.Select(c => c.Target));
        List<string> ids = page.Items.Items.OfType<MusicItem.ArtistItem>().Select(i => i.Value.BrowseId).ToList();
        Assert.NotEmpty(ids);
        Assert.All(ids, id => Assert.StartsWith("UC", id, StringComparison.Ordinal));
    }

    [Fact]
    public void ASortReloadIsASectionListContinuationWithItsHeader()
    {
        LibraryPage page = ParseLibrary("library-reload");
        Assert.Equal("A to Z", page.SortOptions.FirstOrDefault(s => s.IsSelected)?.Title);
        Assert.Single(page.Items.Items);
    }

    [Fact]
    public void AShowInsideAlbumsPassesThroughAsAPodcast()
    {
        Assert.Equal(["album", "album", "podcast"], ParseLibrary("library-albums").Items.Items.Select(Kind));
    }

    [Fact]
    public void ContinuationReadsGridAndShelfRoots()
    {
        Page<MusicItem> grid = LibraryParser.ParseContinuation(Fixture.Json("library-continuation"));
        Assert.Single(grid.Items);
        Assert.Null(grid.Continuation);
        InnerTubeException ex = Assert.Throws<InnerTubeException>(
            () => LibraryParser.ParseContinuation(JsonNode.Parse("{}")!));
        Assert.Equal(InnerTubeErrorKind.UnexpectedResponse, ex.Kind);
    }

    [Fact]
    public void GuestLibraryIsAnEmptyPage()
    {
        LibraryPage page = ParseLibrary("library-guest");
        Assert.Empty(page.Items.Items);
        Assert.Null(page.Items.Continuation);
        Assert.Empty(page.Sections);
    }

    [Fact]
    public void GuideListsPlaylistsInOrderWithLikedMusicFirst()
    {
        var playlists = GuideParser.Parse(Fixture.Json("guide"));
        Assert.Equal(
            ["Liked music", "Episodes for Later", "Placeholder playlist 1", "Placeholder playlist 2"],
            playlists.Select(p => p.Title));
        Assert.Equal(BrowseTarget.LikedMusic.BrowseId, playlists[0].BrowseId);
        Assert.All(playlists, p =>
        {
            Assert.Null(p.Subtitle);
            Assert.NotNull(p.ThumbnailUrl);
        });
    }

    [Fact]
    public void GuestGuideHasNoPlaylists()
    {
        Assert.Empty(GuideParser.Parse(Fixture.Json("guide-guest")));
    }

    [Fact]
    public void GuideRecursesIntoCollapsibleSectionsInOrder()
    {
        static JsonObject Entry(string title, string id) => new()
        {
            ["guideEntryRenderer"] = new JsonObject
            {
                ["formattedTitle"] = new JsonObject { ["simpleText"] = title },
                ["navigationEndpoint"] = new JsonObject
                {
                    ["browseEndpoint"] = new JsonObject { ["browseId"] = id },
                },
            },
        };

        JsonObject collapsible = new()
        {
            ["guideCollapsibleSectionEntryRenderer"] = new JsonObject
            {
                ["headerEntry"] = Entry("Playlists", "FEmusic_liked_playlists"),
                ["sectionItems"] = new JsonArray { Entry("A", "VLPLa"), Entry("B", "VLPLb") },
            },
        };
        JsonObject json = new()
        {
            ["items"] = new JsonArray { new JsonObject { ["guideSectionRenderer"] = new JsonObject { ["items"] = new JsonArray { collapsible } } } },
        };

        Assert.Equal(["A", "B"], GuideParser.Parse(json).Select(p => p.Title));
    }
}
