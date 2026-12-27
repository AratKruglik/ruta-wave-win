using System.Globalization;
using System.Text.Json.Nodes;
using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;
using Xunit;

namespace RutaWave.InnerTube.Tests;

public sealed class ItemParserTests
{
    private static JsonNode ParseJson(string text) => JsonNode.Parse(text)!;

    private static string Browse(string id, string pageType) =>
        "{\"browseEndpoint\":{\"browseId\":\"" + id + "\",\"browseEndpointContextSupportedConfigs\":{\"browseEndpointContextMusicConfig\":{\"pageType\":\"" + pageType + "\"}}}}";

    private static string Watch(string id, string? type = null)
    {
        string config = type is not null
            ? ",\"watchEndpointMusicSupportedConfigs\":{\"watchEndpointMusicConfig\":{\"musicVideoType\":\"" + type + "\"}}"
            : string.Empty;
        return "{\"watchEndpoint\":{\"videoId\":\"" + id + "\"" + config + "}}";
    }

    private static string TwoRow(string endpoint, string title = "Title", string extra = "") =>
        "{\"musicTwoRowItemRenderer\":{\"navigationEndpoint\":" + endpoint + ",\"title\":{\"runs\":[{\"text\":\"" + title + "\"}]}" + extra + "}}";

    private static string Row(string? endpoint = null, string titleRun = "{\"text\":\"Title\"}", string extra = "")
    {
        string nav = endpoint is not null ? "\"navigationEndpoint\":" + endpoint + "," : string.Empty;
        return "{\"musicResponsiveListItemRenderer\":{" + nav + "\"flexColumns\":[{\"musicResponsiveListItemFlexColumnRenderer\":{\"text\":{\"runs\":[" + titleRun + "]}}}]" + extra + "}}";
    }

    [Fact]
    public void GreyedOutRowIsKeptButUnavailable()
    {
        const string policy = ",\"musicItemRendererDisplayPolicy\":\"MUSIC_ITEM_RENDERER_DISPLAY_POLICY_GREY_OUT\"";
        const string ids = ",\"playlistItemData\":{\"videoId\":\"v9\",\"playlistSetVideoId\":\"s9\"}";
        Track grey = Assert.IsType<MusicItem.TrackItem>(ItemParser.Item(ParseJson(Row(extra: ids + policy)))).Value;
        Assert.Equal(VideoId.Create("v9"), grey.VideoId);
        Assert.False(grey.IsAvailable);

        Track normal = Assert.IsType<MusicItem.TrackItem>(ItemParser.Item(ParseJson(Row(endpoint: Watch("v1"))))).Value;
        Assert.True(normal.IsAvailable);
    }

    private static Track? LikedRow(string? menu, string? endpoint = null)
    {
        string extra = menu is not null ? ",\"menu\":{\"menuRenderer\":" + menu + "}" : string.Empty;
        endpoint ??= Watch("v1", "MUSIC_VIDEO_TYPE_ATV");
        return ItemParser.Item(ParseJson(Row(endpoint: endpoint, extra: extra))) is MusicItem.TrackItem track
            ? track.Value
            : null;
    }

    private static string Buttons(string status) =>
        "{\"topLevelButtons\":[{\"likeButtonRenderer\":{\"likeStatus\":\"" + status + "\"}}]}";

    [Fact]
    public void LikeStatusIsReadFromTheRowMenu()
    {
        Assert.Equal(Rating.Like, LikedRow(Buttons("LIKE"))?.Rating);
        Assert.Equal(Rating.Dislike, LikedRow(Buttons("DISLIKE"))?.Rating);
        Assert.Equal(Rating.Indifferent, LikedRow(Buttons("INDIFFERENT"))?.Rating);
    }

    [Fact]
    public void MissingOrUnknownLikeStatusLeavesRatingNull()
    {
        Track noMenu = Assert.IsType<Track>(LikedRow(null));
        Assert.Null(noMenu.Rating);
        Assert.Null(LikedRow("{\"items\":[]}")?.Rating);
        Assert.Null(LikedRow(Buttons("SOMETHING_NEW"))?.Rating);
    }

    [Fact]
    public void LikeButtonNeedNotBeTheFirstTopLevelButton()
    {
        const string menu = "{\"topLevelButtons\":[{\"buttonRenderer\":{}},{\"likeButtonRenderer\":{\"likeStatus\":\"LIKE\"}}]}";
        Assert.Equal(Rating.Like, LikedRow(menu)?.Rating);
    }

    [Fact]
    public void NonSongRowsDoNotCarryARating()
    {
        string extra = ",\"menu\":{\"menuRenderer\":" + Buttons("LIKE") + "}";
        MusicItem? item = ItemParser.Item(ParseJson(Row(endpoint: Browse("MPREb_1", "MUSIC_PAGE_TYPE_ALBUM"), extra: extra)));
        Assert.IsType<MusicItem.AlbumItem>(item);
    }

    [Fact]
    public void BrowsePageTypeDecidesAlbumArtistPlaylist()
    {
        Album album = Assert.IsType<MusicItem.AlbumItem>(ItemParser.Item(ParseJson(TwoRow(Browse("MPREb_1", "MUSIC_PAGE_TYPE_ALBUM"))))).Value;
        Assert.Equal("MPREb_1", album.BrowseId);
        Assert.Equal(
            new MusicItem.ArtistItem(new Artist("UC1", "Title")),
            ItemParser.Item(ParseJson(TwoRow(Browse("UC1", "MUSIC_PAGE_TYPE_ARTIST")))));
        Assert.Equal(
            new MusicItem.PlaylistItem(new Playlist("VLPL1", "Title")),
            ItemParser.Item(ParseJson(TwoRow(Browse("VLPL1", "MUSIC_PAGE_TYPE_PLAYLIST")))));
    }

    [Fact]
    public void ThumbnailSchemeIsHttpsOnly()
    {
        Uri? Cover(string url)
        {
            string extra = ",\"thumbnailRenderer\":{\"musicThumbnailRenderer\":{\"thumbnail\":{\"thumbnails\":[{\"url\":\"" + url + "\"}]}}}";
            Playlist playlist = Assert.IsType<MusicItem.PlaylistItem>(
                ItemParser.Item(ParseJson(TwoRow(Browse("VLPL1", "MUSIC_PAGE_TYPE_PLAYLIST"), extra: extra)))).Value;
            return playlist.ThumbnailUrl;
        }

        Assert.Equal(new Uri("https://lh3.googleusercontent.com/a=w226"), Cover("//lh3.googleusercontent.com/a=w226"));
        Assert.Null(Cover("http://lh3.googleusercontent.com/a=w226"));
    }

    [Fact]
    public void AlbumCardKeepsItsBrowseParams()
    {
        const string endpoint = "{\"browseEndpoint\":{\"browseId\":\"MPREb_1\",\"params\":\"p1\",\"browseEndpointContextSupportedConfigs\":{\"browseEndpointContextMusicConfig\":{\"pageType\":\"MUSIC_PAGE_TYPE_ALBUM\"}}}}";
        Album album = Assert.IsType<MusicItem.AlbumItem>(ItemParser.Item(ParseJson(TwoRow(endpoint)))).Value;
        Assert.Equal("p1", album.Params);
    }

    [Fact]
    public void UserChannelsAreSkipped()
    {
        Assert.Null(ItemParser.Item(ParseJson(TwoRow(Browse("X", "MUSIC_PAGE_TYPE_USER_CHANNEL")))));
    }

    [Fact]
    public void ChannelReadsAUserChannelRow()
    {
        const string columns = ",\"flexColumns\":[{\"musicResponsiveListItemFlexColumnRenderer\":{\"text\":{\"runs\":[{\"text\":\"Name\"}]}}},{\"musicResponsiveListItemFlexColumnRenderer\":{\"text\":{\"runs\":[{\"text\":\"10 subscribers\"}]}}}]";
        string block = "{\"musicResponsiveListItemRenderer\":{\"navigationEndpoint\":" + Browse("UCabc123", "MUSIC_PAGE_TYPE_USER_CHANNEL") + columns + "}}";
        Artist? channel = ItemParser.Channel(ParseJson(block));
        Assert.Equal(new Artist("UCabc123", "Name", "10 subscribers"), channel);
        Assert.Null(ItemParser.Item(ParseJson(block)));
    }

    [Fact]
    public void ChannelRejectsArtistAndNonChannelRows()
    {
        Assert.Null(ItemParser.Channel(ParseJson(Row(endpoint: Browse("UCabc123", "MUSIC_PAGE_TYPE_ARTIST")))));
        Assert.Null(ItemParser.Channel(ParseJson(Row(endpoint: Browse("X1", "MUSIC_PAGE_TYPE_USER_CHANNEL")))));
        Assert.Null(ItemParser.Channel(ParseJson(TwoRow(Browse("UCabc123", "MUSIC_PAGE_TYPE_USER_CHANNEL")))));
    }

    [Fact]
    public void ShowAndEpisodePagesAreRecognised()
    {
        Assert.Equal(
            new MusicItem.PodcastItem(new Podcast("MPSPPL1", "Title")),
            ItemParser.Item(ParseJson(TwoRow(Browse("MPSPPL1", "MUSIC_PAGE_TYPE_PODCAST_SHOW_DETAIL_PAGE")))));
        Assert.Equal(
            new MusicItem.EpisodeItem(new Episode(VideoId.Create("abc"), "Title")),
            ItemParser.Item(ParseJson(TwoRow(Browse("MPEDabc", "MUSIC_PAGE_TYPE_NON_MUSIC_AUDIO_TRACK_PAGE")))));
        Assert.Null(ItemParser.Item(ParseJson(TwoRow(Browse("MPEDa b", "MUSIC_PAGE_TYPE_NON_MUSIC_AUDIO_TRACK_PAGE")))));
    }

    [Fact]
    public void PodcastIdHelpersStripTheirPrefix()
    {
        Assert.Equal(VideoId.Create("_JTOeHJLkhM"), Episode.VideoIdFromBrowseId("MPED_JTOeHJLkhM"));
        Assert.Null(Episode.VideoIdFromBrowseId("MPSPPL1"));
        Assert.Equal(PlaylistId.Create("PL1"), new Podcast("MPSPPL1", "T").PlaylistId);
        Assert.Null(new Podcast("VLPL1", "T").PlaylistId);
    }

    [Fact]
    public void WatchEndpointDecidesSongOrVideo()
    {
        Assert.Equal(
            new MusicItem.TrackItem(new Track(VideoId.Create("v1"), "Title")),
            ItemParser.Item(ParseJson(TwoRow(Watch("v1", "MUSIC_VIDEO_TYPE_ATV")))));
        Assert.Equal(
            new MusicItem.TrackItem(new Track(VideoId.Create("v2"), "Title")),
            ItemParser.Item(ParseJson(TwoRow(Watch("v2")))));
        foreach (string type in new[] { "MUSIC_VIDEO_TYPE_OMV", "MUSIC_VIDEO_TYPE_UGC" })
        {
            Assert.Equal(
                new MusicItem.TrackItem(new Track(VideoId.Create("v3"), "Title", IsVideo: true)),
                ItemParser.Item(ParseJson(TwoRow(Watch("v3", type)))));
        }

        Assert.Equal(
            new MusicItem.EpisodeItem(new Episode(VideoId.Create("v4"), "Title")),
            ItemParser.Item(ParseJson(TwoRow(Watch("v4", "MUSIC_VIDEO_TYPE_PODCAST_EPISODE")))));
    }

    [Fact]
    public void RadioCardIsAPlaylist()
    {
        const string endpoint = "{\"watchPlaylistEndpoint\":{\"playlistId\":\"RD1\"}}";
        Assert.Equal(
            new MusicItem.PlaylistItem(new Playlist("RD1", "Title", PlayTarget: new WatchTarget(PlaylistId: PlaylistId.Create("RD1")))),
            ItemParser.Item(ParseJson(TwoRow(endpoint))));
    }

    [Fact]
    public void OverlayPlayButtonIsTheCardsPlayTarget()
    {
        const string overlay = ",\"thumbnailOverlay\":{\"musicItemThumbnailOverlayRenderer\":{\"content\":{\"musicPlayButtonRenderer\":{\"playNavigationEndpoint\":{\"watchPlaylistEndpoint\":{\"playlistId\":\"OLAK5uy_x\",\"params\":\"wAEB\"}}}}}}";
        Album album = Assert.IsType<MusicItem.AlbumItem>(ItemParser.Item(ParseJson(TwoRow(Browse("MPREb1", "MUSIC_PAGE_TYPE_ALBUM"), extra: overlay)))).Value;
        Assert.Equal(new WatchTarget(PlaylistId: PlaylistId.Create("OLAK5uy_x"), Params: "wAEB"), album.PlayTarget);
    }

    [Fact]
    public void MenuEndpointsDoNotChangeTheKind()
    {
        string menu = ",\"menu\":{\"menuRenderer\":{\"items\":[{\"menuNavigationItemRenderer\":{\"navigationEndpoint\":" + Browse("UCmenu", "MUSIC_PAGE_TYPE_ARTIST") + "}},{\"menuNavigationItemRenderer\":{\"navigationEndpoint\":" + Browse("MPREbmenu", "MUSIC_PAGE_TYPE_ALBUM") + "}}]}}";
        string titleRun = "{\"text\":\"Title\",\"navigationEndpoint\":" + Watch("v1", "MUSIC_VIDEO_TYPE_ATV") + "}";
        Assert.Equal(
            new MusicItem.TrackItem(new Track(VideoId.Create("v1"), "Title")),
            ItemParser.Item(ParseJson(Row(titleRun: titleRun, extra: menu))));
    }

    [Fact]
    public void ListRowUsesItsOwnEndpointsInOrder()
    {
        string overlay = ",\"overlay\":{\"musicItemThumbnailOverlayRenderer\":{\"content\":{\"musicPlayButtonRenderer\":{\"playNavigationEndpoint\":" + Watch("ov", "MUSIC_VIDEO_TYPE_PODCAST_EPISODE") + "}}}}";
        Assert.Equal(new MusicItem.EpisodeItem(new Episode(VideoId.Create("ov"), "Title")), ItemParser.Item(ParseJson(Row(extra: overlay))));
        Assert.Equal(new MusicItem.ArtistItem(new Artist("UC1", "Title")), ItemParser.Item(ParseJson(Row(endpoint: Browse("UC1", "MUSIC_PAGE_TYPE_ARTIST"), extra: overlay))));
        Assert.Equal(new MusicItem.TrackItem(new Track(VideoId.Create("pl"), "Title")), ItemParser.Item(ParseJson(Row(extra: ",\"playlistItemData\":{\"videoId\":\"pl\"}"))));
        Assert.Null(ItemParser.Item(ParseJson(Row())));
    }

    [Fact]
    public void PodcastEpisodeRowIsAnEpisodeAndNeverASongOrPlaylistRow()
    {
        string overlay = ",\"overlay\":{\"musicItemThumbnailOverlayRenderer\":{\"content\":{\"musicPlayButtonRenderer\":{\"playNavigationEndpoint\":" + Watch("ep", "MUSIC_VIDEO_TYPE_PODCAST_EPISODE") + "}}}},\"playlistItemData\":{\"videoId\":\"ep\",\"playlistSetVideoId\":\"s1\"}";
        string titleRun = "{\"text\":\"Episode\",\"navigationEndpoint\":" + Browse("MPEDep", "MUSIC_PAGE_TYPE_NON_MUSIC_AUDIO_TRACK_PAGE") + "}";
        JsonNode block = ParseJson(Row(titleRun: titleRun, extra: overlay));
        Assert.Equal(new MusicItem.EpisodeItem(new Episode(VideoId.Create("ep"), "Episode")), ItemParser.Item(block));
        Assert.Null(ItemParser.Song(block));
        Assert.Null(ItemParser.PlaylistRow(block));
        Assert.Null(ItemParser.LibraryItem(block));
    }

    private static JsonNode EpisodeRow(string progress, string policy = "") =>
        ParseJson(
            "{\"musicMultiRowListItemRenderer\":{\"title\":{\"runs\":[{\"text\":\"Ep\",\"navigationEndpoint\":"
            + Browse("MPEDep", "MUSIC_PAGE_TYPE_NON_MUSIC_AUDIO_TRACK_PAGE")
            + "}]},\"onTap\":" + Watch("ep", "MUSIC_VIDEO_TYPE_PODCAST_EPISODE")
            + ",\"subtitle\":{\"runs\":[{\"text\":\"626K views\"},{\"text\":\" \\u2022 \"},{\"text\":\"2d ago\"}]},\"description\":{\"runs\":[{\"text\":\"About it\"}]}"
            + policy
            + ",\"playbackProgress\":{\"musicPlaybackProgressRenderer\":{" + progress
            + ",\"durationText\":{\"runs\":[{\"text\":\" \\u2022 \"},{\"text\":\"2 hr 53 min\"}]},\"playedText\":{\"runs\":[{\"text\":\" \\u2022 \"},{\"text\":\"Played\"}]}}}}}");

    [Fact]
    public void ShowPageRowCarriesDurationTextDescriptionAndProgress()
    {
        JsonNode block = EpisodeRow("\"playbackProgressPercentage\":40");
        Assert.Equal(
            new Episode(VideoId.Create("ep"), "Ep", "626K views \u2022 2d ago", Description: "About it", DurationText: "2 hr 53 min", PlayedPercent: 40),
            ItemParser.Episode(block));
    }

    [Theory]
    [InlineData(-5.0, 0)]
    [InlineData(0.0, 0)]
    [InlineData(100.0, 100)]
    [InlineData(250.0, 100)]
    public void ProgressIsClampedToAPercentage(double raw, int expected)
    {
        JsonNode block = EpisodeRow("\"playbackProgressPercentage\":" + raw.ToString(CultureInfo.InvariantCulture));
        Assert.Equal(expected, ItemParser.Episode(block)?.PlayedPercent);
    }

    [Fact]
    public void RowWithoutProgressHasNoPercentAndAGreyedRowIsUnavailable()
    {
        const string grey = ",\"musicItemRendererDisplayPolicy\":\"MUSIC_ITEM_RENDERER_DISPLAY_POLICY_GREY_OUT\"";
        JsonNode block = EpisodeRow("\"videoPlaybackPositionFeedbackToken\":\"PLACEHOLDER_FEEDBACK_1\"", grey);
        Assert.Null(ItemParser.Episode(block)?.PlayedPercent);
        Assert.False(ItemParser.Episode(block)?.IsAvailable);
    }

    [Fact]
    public void ItemWithoutTitleOrIdentityIsDropped()
    {
        Assert.Null(ItemParser.Item(ParseJson("{\"musicTwoRowItemRenderer\":{\"navigationEndpoint\":" + Watch("v1") + "}}")));
        Assert.Null(ItemParser.Item(ParseJson(TwoRow("{\"watchEndpoint\":{\"videoId\":\"\"}}"))));
        Assert.Null(ItemParser.Item(ParseJson(TwoRow(Browse("", "MUSIC_PAGE_TYPE_ALBUM")))));
        Assert.Null(ItemParser.Item(ParseJson("{\"somethingElseRenderer\":{}}")));
    }

    [Fact]
    public void ExplicitBadgeAndDuration()
    {
        const string badge = ",\"badges\":[{\"musicInlineBadgeRenderer\":{\"icon\":{\"iconType\":\"MUSIC_EXPLICIT_BADGE\"}}}]";
        string renderer = "{\"musicResponsiveListItemRenderer\":{\"navigationEndpoint\":" + Watch("v1")
            + ",\"flexColumns\":[{\"musicResponsiveListItemFlexColumnRenderer\":{\"text\":{\"runs\":[{\"text\":\"Title\"}]}}},"
            + "{\"musicResponsiveListItemFlexColumnRenderer\":{\"text\":{\"runs\":[{\"text\":\"Artist\"},{\"text\":\" • \"},{\"text\":\"12M plays\"},{\"text\":\" • \"},{\"text\":\"1:02:03\"}]}}}]"
            + badge + "}}";
        Track song = Assert.IsType<MusicItem.TrackItem>(ItemParser.Item(ParseJson(renderer))).Value;
        Assert.True(song.IsExplicit);
        Assert.Equal(TimeSpan.FromSeconds(3723), song.Duration);
        Assert.Equal("Artist • 12M plays • 1:02:03", song.Subtitle);
    }

    [Theory]
    [InlineData("0:59", 59)]
    [InlineData("4:48", 288)]
    [InlineData("1:02:03", 3723)]
    [InlineData("9999:59:59", 35_999_999)]
    public void DurationTextBecomesSeconds(string text, int seconds)
    {
        Assert.Equal(TimeSpan.FromSeconds(seconds), ItemParser.ParseDuration(text));
    }

    [Theory]
    [InlineData("")]
    [InlineData("12M plays")]
    [InlineData("4:8")]
    [InlineData("1:2:3:4:5")]
    [InlineData("99999:00")]
    [InlineData("1:02:03:04")]
    public void TextThatIsNotADurationIsIgnored(string text)
    {
        Assert.Null(ItemParser.ParseDuration(text));
    }

    [Fact]
    public void RowWithAnInvalidVideoIdIsDropped()
    {
        Assert.Null(ItemParser.Item(ParseJson(Row(endpoint: Watch("bad id")))));
        Assert.Null(ItemParser.Item(ParseJson(Row(endpoint: Watch(new string('a', 65))))));
    }

    [Fact]
    public void SubtitleLinksBecomeArtistsAndAlbum()
    {
        string subtitle = ",\"subtitle\":{\"runs\":[{\"text\":\"Single\"},{\"text\":\" • \"},"
            + "{\"text\":\"Ann\",\"navigationEndpoint\":" + Browse("UCa", "MUSIC_PAGE_TYPE_ARTIST") + "},{\"text\":\" & \"},"
            + "{\"text\":\"Bob\",\"navigationEndpoint\":" + Browse("UCb", "MUSIC_PAGE_TYPE_ARTIST") + "},{\"text\":\" • \"},"
            + "{\"text\":\"Disc\",\"navigationEndpoint\":" + Browse("MPREb_d", "MUSIC_PAGE_TYPE_ALBUM") + "}]}";
        Track song = Assert.IsType<MusicItem.TrackItem>(ItemParser.Item(ParseJson(TwoRow(Watch("v1"), extra: subtitle)))).Value;
        Assert.Equal(new EquatableList<ItemRef>([new ItemRef("Ann", "UCa"), new ItemRef("Bob", "UCb")]), song.Artists);
        Assert.Equal(new ItemRef("Disc", "MPREb_d"), song.Album);
        Assert.Equal("Single • Ann & Bob • Disc", song.Subtitle);
    }

    [Fact]
    public void ThumbnailOutsideTheAllowlistBecomesNull()
    {
        Uri? GetUrl(string value)
        {
            string thumbnail = ",\"thumbnailRenderer\":{\"musicThumbnailRenderer\":{\"thumbnail\":{\"thumbnails\":[{\"url\":\"" + value + "\"}]}}}";
            Playlist playlist = Assert.IsType<MusicItem.PlaylistItem>(
                ItemParser.Item(ParseJson(TwoRow(Browse("VL1", "MUSIC_PAGE_TYPE_PLAYLIST"), extra: thumbnail)))).Value;
            return playlist.ThumbnailUrl;
        }

        Assert.Equal(new Uri("https://yt3.googleusercontent.com/a=w226"), GetUrl("https://yt3.googleusercontent.com/a=w226"));
        Assert.Null(GetUrl("https://www.youtube.com/img/music/x.png"));
        Assert.Null(GetUrl("http://yt3.googleusercontent.com/a"));
    }

    [Theory]
    [InlineData("ARROW_DROP_UP", ChartTrend.Up)]
    [InlineData("ARROW_DROP_DOWN", ChartTrend.Down)]
    [InlineData("ARROW_CHART_NEUTRAL", ChartTrend.Neutral)]
    public void RankTrendFromIcon(string icon, ChartTrend trend)
    {
        string index = ",\"customIndexColumn\":{\"musicCustomIndexColumnRenderer\":{\"text\":{\"runs\":[{\"text\":\"7\"}]},\"icon\":{\"iconType\":\"" + icon + "\"}}}";
        Track song = Assert.IsType<MusicItem.TrackItem>(ItemParser.Item(ParseJson(Row(endpoint: Watch("v1"), extra: index)))).Value;
        Assert.Equal(new ChartRank(7, trend), song.Rank);
    }

    [Fact]
    public void RankWithoutIconHasNoTrend()
    {
        const string index = ",\"customIndexColumn\":{\"musicCustomIndexColumnRenderer\":{\"text\":{\"runs\":[{\"text\":\"3\"}]}}}";
        Track song = Assert.IsType<MusicItem.TrackItem>(ItemParser.Item(ParseJson(Row(endpoint: Watch("v1"), extra: index)))).Value;
        Assert.Equal(new ChartRank(3, null), song.Rank);
    }

    [Fact]
    public void NavigationButtonBecomesALink()
    {
        const string button = "{\"musicNavigationButtonRenderer\":{\"buttonText\":{\"runs\":[{\"text\":\"Chill\"}]},\"clickCommand\":{\"browseEndpoint\":{\"browseId\":\"FEmusic_moods_and_genres_category\",\"params\":\"p1\"}}}}";
        Assert.Equal(
            new MusicItem.LinkItem(new NavigationLink("Chill", new BrowseTarget("FEmusic_moods_and_genres_category", "p1"))),
            ItemParser.Item(ParseJson(button)));

        string colored = button.Replace("\"clickCommand\"", "\"solid\":{\"leftStripeColor\":4288988671},\"clickCommand\"", StringComparison.Ordinal);
        Assert.Equal(
            new MusicItem.LinkItem(new NavigationLink("Chill", new BrowseTarget("FEmusic_moods_and_genres_category", "p1"), 4288988671u)),
            ItemParser.Item(ParseJson(colored)));
    }

    [Fact]
    public void PlayAllButtonIsNotAMoreTarget()
    {
        string shelf = "{\"musicCarouselShelfRenderer\":{\"header\":{\"musicCarouselShelfBasicHeaderRenderer\":{\"title\":{\"runs\":[{\"text\":\"T\"}]},\"moreContentButton\":{\"buttonRenderer\":{\"navigationEndpoint\":" + Watch("v1") + "}}}},\"contents\":[" + TwoRow(Watch("v1")) + "]}}";
        Assert.Null(ItemParser.Section(ParseJson(shelf))?.More);
    }

    [Fact]
    public void TitleRunEndpointIsTheMoreFallback()
    {
        string shelf = "{\"musicCarouselShelfRenderer\":{\"header\":{\"musicCarouselShelfBasicHeaderRenderer\":{\"title\":{\"runs\":[{\"text\":\"T\",\"navigationEndpoint\":{\"browseEndpoint\":{\"browseId\":\"FEx\",\"params\":\"p\"}}}]}}},\"contents\":[" + TwoRow(Watch("v1")) + "]}}";
        Assert.Equal(new BrowseTarget("FEx", "p"), ItemParser.Section(ParseJson(shelf))?.More);
    }

    [Fact]
    public void ShelfWhoseItemsAllDropIsDropped()
    {
        string shelf = "{\"musicCarouselShelfRenderer\":{\"contents\":[" + TwoRow(Browse("X", "MUSIC_PAGE_TYPE_USER_CHANNEL")) + "]}}";
        Assert.Null(ItemParser.Section(ParseJson(shelf)));
    }
}
