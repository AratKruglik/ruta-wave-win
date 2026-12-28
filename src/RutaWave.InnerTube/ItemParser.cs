using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;

namespace RutaWave.InnerTube;

/// <summary>
/// Parses InnerTube item and section renderers into <see cref="RutaWave.Music.Catalog"/> types.
/// Item kind is decided solely from the navigation endpoint, never from localised labels.
/// </summary>
internal static partial class ItemParser
{
    private static readonly char[] DurationTrimChars = [' ', '\u2022'];

    [GeneratedRegex(@"\A[0-9]{1,4}(:[0-9]{2}){1,2}\z")]
    private static partial Regex DurationRegex();

    private abstract record Destination
    {
        public sealed record Song(VideoId VideoId, PlaylistId? PlaylistId, bool IsVideo) : Destination;
        public sealed record AlbumDest(string BrowseId, string? Params) : Destination;
        public sealed record ArtistDest(string BrowseId) : Destination;
        public sealed record PlaylistDest(string BrowseId) : Destination;
        public sealed record PodcastDest(string BrowseId) : Destination;
        public sealed record EpisodeDest(VideoId VideoId) : Destination;
    }

    internal static MusicItem? Item(JsonNode block)
    {
        if (block.Get("musicTwoRowItemRenderer") is JsonNode twoRow)
        {
            return TwoRow(twoRow);
        }

        if (block.Get("musicResponsiveListItemRenderer") is JsonNode listRow)
        {
            return ListRow(listRow);
        }

        if (block.Get("musicNavigationButtonRenderer") is JsonNode link)
        {
            return Link(link);
        }

        if (block.Get("musicMultiRowListItemRenderer") is JsonNode multiRow)
        {
            return MultiRow(multiRow);
        }

        return null;
    }

    /// <summary>A library list holds music only: an episode would play, but it is not a song to like or queue.</summary>
    internal static MusicItem? LibraryItem(JsonNode block)
    {
        MusicItem? parsed = Item(block);
        if (parsed is MusicItem.EpisodeItem)
        {
            return null;
        }

        // "New episodes" is an auto-playlist of episode rows only, which a playlist page drops: it would open empty.
        if (parsed is MusicItem.PlaylistItem { Value.BrowseId: "VLRDPN" })
        {
            return null;
        }

        return parsed;
    }

    /// <summary>A subscribed podcast channel row. User channels are skipped everywhere else (profiles of private individuals).</summary>
    internal static Artist? Channel(JsonNode block)
    {
        JsonNode? renderer = block.Get("musicResponsiveListItemRenderer");
        JsonNode? browse = renderer.Get("navigationEndpoint").Get("browseEndpoint");
        if (renderer is null || browse is null || PageType(browse) != "MUSIC_PAGE_TYPE_USER_CHANNEL")
        {
            return null;
        }

        string? browseId = browse.Get("browseId").AsString();
        if (browseId is null || !browseId.StartsWith("UC", StringComparison.Ordinal) || !ChannelId.TryCreate(browseId, out _))
        {
            return null;
        }

        List<JsonNode> columns = FlexColumns(renderer);
        string? name = columns.Count > 0 ? InnerTubeJson.Text(columns[0]) : null;
        if (name is null)
        {
            return null;
        }

        string subtitle = string.Join(" • ", columns.Skip(1).Select(InnerTubeJson.Text).Where(static s => s is not null));
        return new Artist(
            BrowseId: browseId,
            Name: name,
            Subtitle: subtitle.Length == 0 ? null : subtitle,
            ThumbnailUrl: InnerTubeJson.LastThumbnailUri(Thumbnail(renderer.Get("thumbnail"))));
    }

    internal static Episode? Episode(JsonNode block) =>
        Item(block) is MusicItem.EpisodeItem item ? item.Value : null;

    internal static Track? Song(JsonNode block) =>
        Item(block) is MusicItem.TrackItem item ? item.Value : null;

    internal static Track? PlaylistRow(JsonNode block)
    {
        Track? song = Song(block);
        if (song is null)
        {
            return null;
        }

        string? setVideoId = block.Get("musicResponsiveListItemRenderer").Get("playlistItemData").Get("playlistSetVideoId").AsString();
        if (setVideoId is not null)
        {
            song = song.WithPlaylistSetVideoId(setVideoId);
        }

        return song;
    }

    internal static Shelf? Section(JsonNode block)
    {
        Shelf shelf;
        if (block.Get("musicCarouselShelfRenderer") is JsonNode carousel)
        {
            JsonArray? contents = carousel.Get("contents").AsArrayOrNull();
            JsonNode? header = carousel.Get("header").Get("musicCarouselShelfBasicHeaderRenderer");
            ShelfLayout layout = contents.At(0).Get("musicResponsiveListItemRenderer") is not null
                ? ShelfLayout.Rows
                : ShelfLayout.Cards;
            shelf = MakeShelf(
                title: header.Get("title"),
                strapline: header.Get("strapline"),
                moreCandidates: MoreCandidates(header),
                layout: layout,
                contents: contents);
        }
        else if (block.Get("gridRenderer") is JsonNode grid)
        {
            shelf = MakeShelf(
                title: grid.Get("header").Get("gridHeaderRenderer").Get("title"),
                strapline: null,
                moreCandidates: [],
                layout: ShelfLayout.Grid,
                contents: grid.Get("items").AsArrayOrNull());
        }
        else if (block.Get("musicShelfRenderer") is JsonNode list)
        {
            shelf = MakeShelf(
                title: list.Get("title"),
                strapline: null,
                moreCandidates: [list.Get("bottomEndpoint"), list.Get("title").Get("runs").At(0).Get("navigationEndpoint")],
                layout: ShelfLayout.List,
                contents: list.Get("contents").AsArrayOrNull());
        }
        else
        {
            return null;
        }

        if (shelf.Items.Count == 0)
        {
            Blocks.Log("Skipped shelf without supported items");
            return null;
        }

        return shelf;
    }

    /// <summary>An artist, album or playlist from a search card's <c>onTap</c>, or any other item that has no row renderer.</summary>
    internal static MusicItem? Card(JsonNode renderer)
    {
        JsonNode? subscribe = null;
        if (renderer.Get("buttons").AsArrayOrNull() is JsonArray buttons)
        {
            foreach (JsonNode? button in buttons)
            {
                if (button.Get("subscribeButtonRenderer") is JsonNode candidate)
                {
                    subscribe = candidate;
                    break;
                }
            }
        }

        return Build(
            destination: ResolveDestination(renderer.Get("onTap")),
            title: InnerTubeJson.Text(renderer.Get("title")),
            subtitleRuns: renderer.Get("subtitle").Get("runs").AsArrayOrNull(),
            subtitle: null,
            durationRuns: [],
            thumbnail: Thumbnail(renderer.Get("thumbnail")),
            renderer: renderer,
            playTarget: null,
            subscribe: subscribe);
    }

    /// <summary>A cover sits in a <c>musicThumbnailRenderer</c>, or a <c>croppedSquareThumbnailRenderer</c> on generated mixes.</summary>
    internal static JsonNode? Thumbnail(JsonNode? container) =>
        container.Get("musicThumbnailRenderer").Get("thumbnail")
        ?? container.Get("croppedSquareThumbnailRenderer").Get("thumbnail");

    internal static EquatableList<Chip> Chips(JsonNode? chipCloud)
    {
        JsonArray? array = chipCloud.Get("chips").AsArrayOrNull();
        if (array is null || array.Count == 0)
        {
            return default;
        }

        List<Chip> results = [];
        foreach (JsonNode? block in array)
        {
            JsonNode? chip = block.Get("chipCloudChipRenderer");
            string? title = InnerTubeJson.Text(chip.Get("text"));
            if (chip is null || title is null)
            {
                continue;
            }

            JsonNode? endpoint = chip.Get("navigationEndpoint");
            results.Add(new Chip(
                Title: title,
                Target: BrowseTargetOf(endpoint.Get("browseEndpoint")),
                SearchParams: endpoint.Get("searchEndpoint").Get("params").AsString(),
                IsSelected: chip.Get("isSelected").AsBool() ?? false,
                WatchTarget: WatchTargetOf(endpoint.Get("queueUpdateCommand").Get("fetchContentsCommand"))));
        }

        return new EquatableList<Chip>(results);
    }

    /// <summary>Reads a <c>watchEndpoint</c> or a <c>watchPlaylistEndpoint</c> held by <paramref name="parent"/>.</summary>
    internal static WatchTarget? WatchTargetOf(JsonNode? parent)
    {
        JsonNode? endpoint = parent.Get("watchEndpoint") ?? parent.Get("watchPlaylistEndpoint");
        if (endpoint is null)
        {
            return null;
        }

        VideoId? videoId = endpoint.Get("videoId").AsString() is string rawVideo && VideoId.TryCreate(rawVideo, out VideoId parsedVideo)
            ? parsedVideo
            : null;
        PlaylistId? playlistId = endpoint.Get("playlistId").AsString() is string rawPlaylist && PlaylistId.TryCreate(rawPlaylist, out PlaylistId parsedPlaylist)
            ? parsedPlaylist
            : null;

        if (videoId is null && playlistId is null)
        {
            return null;
        }

        return new WatchTarget(videoId, playlistId, endpoint.Get("params").AsString());
    }

    /// <summary>A row of the Up next queue (<c>playlistPanelVideoRenderer</c>).</summary>
    internal static Track? QueueItem(JsonNode renderer)
    {
        if (renderer.Get("unplayableText") is not null)
        {
            return null;
        }

        string? title = InnerTubeJson.Text(renderer.Get("title"));
        if (title is null || ResolveDestination(renderer.Get("navigationEndpoint")) is not Destination.Song song)
        {
            return null;
        }

        JsonNode? byline = renderer.Get("longBylineText");
        IEnumerable<JsonNode?> bylineRuns = byline.Get("runs").AsArrayOrNull() ?? [];
        (EquatableList<ItemRef> artists, ItemRef? album) = Refs(bylineRuns);
        return new Track(
            VideoId: song.VideoId,
            Title: title,
            PlaylistId: song.PlaylistId,
            Subtitle: InnerTubeJson.Text(byline),
            Artists: artists,
            Album: album,
            Duration: Duration(renderer.Get("lengthText").Get("runs").AsArrayOrNull() ?? []),
            ThumbnailUrl: InnerTubeJson.LastThumbnailUri(renderer.Get("thumbnail")),
            IsExplicit: IsExplicit(renderer),
            IsVideo: song.IsVideo);
    }

    internal static BrowseTarget? BrowseTargetOf(JsonNode? endpoint)
    {
        string? browseId = endpoint.Get("browseId").AsString();
        return string.IsNullOrEmpty(browseId) ? null : new BrowseTarget(browseId, endpoint.Get("params").AsString());
    }

    private static Shelf MakeShelf(
        JsonNode? title,
        JsonNode? strapline,
        JsonNode?[] moreCandidates,
        ShelfLayout layout,
        JsonArray? contents)
    {
        BrowseTarget? more = null;
        foreach (JsonNode? candidate in moreCandidates)
        {
            BrowseTarget? target = BrowseTargetOf(candidate.Get("browseEndpoint"));
            if (target is not null)
            {
                more = target;
                break;
            }
        }

        return new Shelf(
            Title: InnerTubeJson.Text(title),
            Layout: layout,
            Items: new EquatableList<MusicItem>(Blocks.ParseBlocks(contents, Item)),
            Strapline: InnerTubeJson.Text(strapline),
            More: more);
    }

    // "Play all" buttons carry a watch endpoint and are not a More target.
    private static JsonNode?[] MoreCandidates(JsonNode? header) =>
    [
        header.Get("moreContentButton").Get("buttonRenderer").Get("navigationEndpoint"),
        header.Get("title").Get("runs").At(0).Get("navigationEndpoint"),
    ];

    private static MusicItem? TwoRow(JsonNode renderer)
    {
        JsonNode? endpoint = renderer.Get("navigationEndpoint") ?? renderer.Get("title").Get("runs").At(0).Get("navigationEndpoint");
        JsonNode? overlay = renderer.Get("thumbnailOverlay")
            .Get("musicItemThumbnailOverlayRenderer")
            .Get("content")
            .Get("musicPlayButtonRenderer")
            .Get("playNavigationEndpoint");
        // A signed-in mix card has an empty overlay: its own endpoint is the play target.
        WatchTarget? playTarget = WatchTargetOf(overlay)
            ?? (endpoint.Get("watchPlaylistEndpoint") is not null ? WatchTargetOf(endpoint) : null);
        return Build(
            destination: ResolveDestination(endpoint),
            title: InnerTubeJson.Text(renderer.Get("title")),
            subtitleRuns: renderer.Get("subtitle").Get("runs").AsArrayOrNull(),
            subtitle: null,
            durationRuns: [],
            thumbnail: Thumbnail(renderer.Get("thumbnailRenderer")),
            renderer: renderer,
            playTarget: playTarget,
            subscribe: null);
    }

    private static MusicItem? ListRow(JsonNode renderer)
    {
        List<JsonNode> columns = FlexColumns(renderer);
        // Only the item's own endpoints decide its kind. Menus hold unrelated artist and album endpoints.
        JsonNode? own = renderer.Get("navigationEndpoint")
            ?? (columns.Count > 0 ? columns[0].Get("runs").At(0).Get("navigationEndpoint") : null)
            ?? renderer.Get("overlay")
                .Get("musicItemThumbnailOverlayRenderer")
                .Get("content")
                .Get("musicPlayButtonRenderer")
                .Get("playNavigationEndpoint");

        Destination? destination;
        if (own is not null)
        {
            destination = ResolveDestination(own);
        }
        else if (renderer.Get("playlistItemData").Get("videoId").AsString() is string rawId
                 && VideoId.TryCreate(rawId, out VideoId videoId))
        {
            destination = new Destination.Song(videoId, null, false);
        }
        else
        {
            destination = null;
        }

        List<JsonNode> details = columns.Count > 1 ? columns.GetRange(1, columns.Count - 1) : [];
        List<JsonNode?> subtitleRuns = [];
        foreach (JsonNode detail in details)
        {
            if (detail.Get("runs").AsArrayOrNull() is JsonArray runs)
            {
                subtitleRuns.AddRange(runs);
            }
        }

        List<JsonNode?> fixedRuns = [];
        if (renderer.Get("fixedColumns").AsArrayOrNull() is JsonArray fixedCols)
        {
            foreach (JsonNode? col in fixedCols)
            {
                if (col.Get("musicResponsiveListItemFixedColumnRenderer").Get("text").Get("runs").AsArrayOrNull() is JsonArray runs)
                {
                    fixedRuns.AddRange(runs);
                }
            }
        }

        string subtitle = string.Join(" • ", details.Select(InnerTubeJson.Text).Where(static s => s is not null));
        return Build(
            destination: destination,
            title: columns.Count > 0 ? InnerTubeJson.Text(columns[0]) : null,
            subtitleRuns: subtitleRuns,
            subtitle: subtitle,
            durationRuns: fixedRuns,
            thumbnail: Thumbnail(renderer.Get("thumbnail")),
            renderer: renderer,
            playTarget: null,
            subscribe: null);
    }

    // A show-page episode row: the whole row taps to play, and its title run opens the episode page, which the app has no screen for.
    private static MusicItem? MultiRow(JsonNode renderer) =>
        Build(
            destination: ResolveDestination(renderer.Get("onTap") ?? renderer.Get("title").Get("runs").At(0).Get("navigationEndpoint")),
            title: InnerTubeJson.Text(renderer.Get("title")),
            subtitleRuns: renderer.Get("subtitle").Get("runs").AsArrayOrNull(),
            subtitle: null,
            durationRuns: [],
            thumbnail: Thumbnail(renderer.Get("thumbnail")),
            renderer: renderer,
            playTarget: null,
            subscribe: null);

    private static MusicItem.LinkItem? Link(JsonNode renderer)
    {
        string? title = InnerTubeJson.Text(renderer.Get("buttonText"));
        BrowseTarget? target = BrowseTargetOf(renderer.Get("clickCommand").Get("browseEndpoint"));
        if (title is null || target is null)
        {
            return null;
        }

        double? rawStripe = renderer.Get("solid").Get("leftStripeColor").AsDouble();
        uint? stripe = rawStripe is double d && d >= 0 && d <= uint.MaxValue && Math.Truncate(d) == d
            ? (uint)d
            : null;
        return new MusicItem.LinkItem(new NavigationLink(title, target, stripe));
    }

    private static Rating? RatingOf(JsonNode renderer)
    {
        if (renderer.Get("menu").Get("menuRenderer").Get("topLevelButtons").AsArrayOrNull() is JsonArray buttons)
        {
            foreach (JsonNode? button in buttons)
            {
                if (button.Get("likeButtonRenderer").Get("likeStatus").AsString() is string status)
                {
                    return RatingFromLikeStatus(status);
                }
            }
        }

        return null;
    }

    internal static Rating? RatingFromLikeStatus(string? likeStatus) => likeStatus switch
    {
        "LIKE" => Rating.Like,
        "DISLIKE" => Rating.Dislike,
        "INDIFFERENT" => Rating.Indifferent,
        _ => null,
    };

    private static MusicItem? Build(
        Destination? destination,
        string? title,
        IEnumerable<JsonNode?>? subtitleRuns,
        string? subtitle,
        IEnumerable<JsonNode?> durationRuns,
        JsonNode? thumbnail,
        JsonNode renderer,
        WatchTarget? playTarget,
        JsonNode? subscribe)
    {
        if (destination is null || title is null)
        {
            return null;
        }

        List<JsonNode?> runs = subtitleRuns as List<JsonNode?> ?? subtitleRuns?.ToList() ?? [];
        string? resolvedSubtitle = subtitle ?? JoinRunText(runs);
        if (string.IsNullOrEmpty(resolvedSubtitle))
        {
            resolvedSubtitle = null;
        }

        (EquatableList<ItemRef> artists, ItemRef? album) = Refs(runs);
        Uri? url = InnerTubeJson.LastThumbnailUri(thumbnail);
        bool explicitBadge = IsExplicit(renderer);
        ChartRank? rank = RankOf(renderer);
        bool isAvailable = renderer.Get("musicItemRendererDisplayPolicy").AsString() != "MUSIC_ITEM_RENDERER_DISPLAY_POLICY_GREY_OUT";

        switch (destination)
        {
            case Destination.Song song:
                return new MusicItem.TrackItem(new Track(
                    VideoId: song.VideoId,
                    Title: title,
                    PlaylistId: song.PlaylistId,
                    Subtitle: resolvedSubtitle,
                    Artists: artists,
                    Album: album,
                    Duration: Duration(runs.Concat(durationRuns)),
                    ThumbnailUrl: url,
                    IsExplicit: explicitBadge,
                    IsVideo: song.IsVideo,
                    Rank: rank,
                    IsAvailable: isAvailable,
                    Rating: RatingOf(renderer)));

            case Destination.AlbumDest albumDest:
                return new MusicItem.AlbumItem(new Album(
                    BrowseId: albumDest.BrowseId,
                    Title: title,
                    Subtitle: resolvedSubtitle,
                    Artists: artists,
                    ThumbnailUrl: url,
                    IsExplicit: explicitBadge,
                    PlayTarget: playTarget,
                    Params: albumDest.Params));

            case Destination.ArtistDest artistDest:
                ChannelId? channelId = subscribe.Get("channelId").AsString() is string rawChannel && ChannelId.TryCreate(rawChannel, out ChannelId parsedChannel)
                    ? parsedChannel
                    : null;
                return new MusicItem.ArtistItem(new Artist(
                    BrowseId: artistDest.BrowseId,
                    Name: title,
                    Subtitle: resolvedSubtitle,
                    ThumbnailUrl: url,
                    Rank: rank,
                    IsSubscribed: subscribe.Get("subscribed").AsBool(),
                    ChannelId: channelId));

            case Destination.PlaylistDest playlistDest:
                return new MusicItem.PlaylistItem(new Playlist(
                    BrowseId: playlistDest.BrowseId,
                    Title: title,
                    Subtitle: resolvedSubtitle,
                    ThumbnailUrl: url,
                    PlayTarget: playTarget));

            case Destination.PodcastDest podcastDest:
                return new MusicItem.PodcastItem(new Podcast(
                    BrowseId: podcastDest.BrowseId,
                    Title: title,
                    Subtitle: resolvedSubtitle,
                    ThumbnailUrl: url,
                    PlayTarget: playTarget));

            case Destination.EpisodeDest episodeDest:
                JsonNode? progress = renderer.Get("playbackProgress").Get("musicPlaybackProgressRenderer");
                string? description = InnerTubeJson.Text(renderer.Get("description"));
                string? durationText = InnerTubeJson.Text(progress.Get("durationText"))?.Trim(DurationTrimChars);
                int? playedPercent = progress.Get("playbackProgressPercentage").AsDouble() is double pct
                    ? (int)Math.Clamp(pct, 0, 100)
                    : null;
                return new MusicItem.EpisodeItem(new Episode(
                    VideoId: episodeDest.VideoId,
                    Title: title,
                    Subtitle: resolvedSubtitle,
                    Podcast: PodcastRef(runs),
                    Description: string.IsNullOrEmpty(description) ? null : description,
                    DurationText: string.IsNullOrEmpty(durationText) ? null : durationText,
                    ThumbnailUrl: url,
                    PlayedPercent: playedPercent,
                    IsAvailable: isAvailable));

            default:
                return null;
        }
    }

    private static Destination? ResolveDestination(JsonNode? endpoint)
    {
        if (endpoint.Get("browseEndpoint") is JsonNode browse)
        {
            string? browseId = browse.Get("browseId").AsString();
            if (!string.IsNullOrEmpty(browseId))
            {
                return PageType(browse) switch
                {
                    "MUSIC_PAGE_TYPE_ALBUM" => new Destination.AlbumDest(browseId, browse.Get("params").AsString()),
                    "MUSIC_PAGE_TYPE_ARTIST" => new Destination.ArtistDest(browseId),
                    // A library artist (`MPLA` + channel id) opens the public artist page.
                    "MUSIC_PAGE_TYPE_LIBRARY_ARTIST" when browseId.StartsWith("MPLAUC", StringComparison.Ordinal) =>
                        new Destination.ArtistDest(browseId[4..]),
                    "MUSIC_PAGE_TYPE_PLAYLIST" => new Destination.PlaylistDest(browseId),
                    "MUSIC_PAGE_TYPE_PODCAST_SHOW_DETAIL_PAGE" => new Destination.PodcastDest(browseId),
                    "MUSIC_PAGE_TYPE_NON_MUSIC_AUDIO_TRACK_PAGE" => Music.Catalog.Episode.VideoIdFromBrowseId(browseId) is VideoId epId
                        ? new Destination.EpisodeDest(epId)
                        : null,
                    _ => null,
                };
            }
        }

        if (endpoint.Get("watchEndpoint") is JsonNode watch
            && watch.Get("videoId").AsString() is string rawVideoId
            && VideoId.TryCreate(rawVideoId, out VideoId videoId))
        {
            string? type = watch.Get("watchEndpointMusicSupportedConfigs")
                .Get("watchEndpointMusicConfig")
                .Get("musicVideoType")
                .AsString();
            PlaylistId? playlistId = watch.Get("playlistId").AsString() is string rawPlaylistId
                && PlaylistId.TryCreate(rawPlaylistId, out PlaylistId parsedPlaylistId)
                ? parsedPlaylistId
                : null;
            return type switch
            {
                null or "MUSIC_VIDEO_TYPE_ATV" or "MUSIC_VIDEO_TYPE_OFFICIAL_SOURCE_MUSIC" =>
                    new Destination.Song(videoId, playlistId, false),
                "MUSIC_VIDEO_TYPE_OMV" or "MUSIC_VIDEO_TYPE_UGC" =>
                    new Destination.Song(videoId, playlistId, true),
                "MUSIC_VIDEO_TYPE_PODCAST_EPISODE" =>
                    new Destination.EpisodeDest(videoId),
                _ => null,
            };
        }

        string? watchPlaylistId = endpoint.Get("watchPlaylistEndpoint").Get("playlistId").AsString();
        return !string.IsNullOrEmpty(watchPlaylistId) ? new Destination.PlaylistDest(watchPlaylistId) : null;
    }

    internal static string? PageType(JsonNode? browse) =>
        browse.Get("browseEndpointContextSupportedConfigs")
            .Get("browseEndpointContextMusicConfig")
            .Get("pageType")
            .AsString();

    internal static (EquatableList<ItemRef> Artists, ItemRef? Album) Refs(IEnumerable<JsonNode?> runs)
    {
        List<ItemRef> artists = [];
        ItemRef? album = null;
        foreach (JsonNode? run in runs)
        {
            JsonNode? browse = run.Get("navigationEndpoint").Get("browseEndpoint");
            string? name = run.Get("text").AsString();
            string? browseId = browse.Get("browseId").AsString();
            if (browse is null || name is null || browseId is null)
            {
                continue;
            }

            switch (PageType(browse))
            {
                case "MUSIC_PAGE_TYPE_ARTIST":
                    artists.Add(new ItemRef(name, browseId));
                    break;
                // A video's or episode's uploader; a `UC…` channel opens as an artist-shaped page (#230).
                case "MUSIC_PAGE_TYPE_USER_CHANNEL" when browseId.StartsWith("UC", StringComparison.Ordinal):
                    artists.Add(new ItemRef(name, browseId));
                    break;
                case "MUSIC_PAGE_TYPE_ALBUM":
                    album ??= new ItemRef(name, browseId);
                    break;
            }
        }

        return (new EquatableList<ItemRef>(artists), album);
    }

    internal static ItemRef? PodcastRef(IEnumerable<JsonNode?> runs)
    {
        foreach (JsonNode? run in runs)
        {
            JsonNode? browse = run.Get("navigationEndpoint").Get("browseEndpoint");
            string? name = run.Get("text").AsString();
            string? browseId = browse.Get("browseId").AsString();
            if (browse is not null && name is not null && browseId is not null
                && PageType(browse) == "MUSIC_PAGE_TYPE_PODCAST_SHOW_DETAIL_PAGE")
            {
                return new ItemRef(name, browseId);
            }
        }

        return null;
    }

    private static TimeSpan? Duration(IEnumerable<JsonNode?> runs)
    {
        TimeSpan? last = null;
        foreach (JsonNode? run in runs)
        {
            if (run.Get("text").AsString() is string text && ParseDuration(text) is TimeSpan parsed)
            {
                last = parsed;
            }
        }

        return last;
    }

    /// <summary>"4:48" or "1:02:03". The server shows these strings, so anything else is not a duration.</summary>
    internal static TimeSpan? ParseDuration(string text)
    {
        if (!DurationRegex().IsMatch(text))
        {
            return null;
        }

        int seconds = 0;
        foreach (string part in text.Split(':'))
        {
            seconds = seconds * 60 + int.Parse(part, CultureInfo.InvariantCulture);
        }

        return TimeSpan.FromSeconds(seconds);
    }

    internal static bool IsExplicit(JsonNode renderer)
    {
        foreach (string key in (ReadOnlySpan<string>)["badges", "subtitleBadges"])
        {
            if (renderer.Get(key).AsArrayOrNull() is not JsonArray badges)
            {
                continue;
            }

            foreach (JsonNode? badge in badges)
            {
                if (badge.Get("musicInlineBadgeRenderer").Get("icon").Get("iconType").AsString() == "MUSIC_EXPLICIT_BADGE")
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static ChartRank? RankOf(JsonNode renderer)
    {
        JsonNode? column = renderer.Get("customIndexColumn").Get("musicCustomIndexColumnRenderer");
        string? positionText = InnerTubeJson.Text(column.Get("text"));
        if (column is null || positionText is null || !int.TryParse(positionText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int position))
        {
            return null;
        }

        ChartTrend? trend = column.Get("icon").Get("iconType").AsString() switch
        {
            "ARROW_DROP_UP" => ChartTrend.Up,
            "ARROW_DROP_DOWN" => ChartTrend.Down,
            "ARROW_CHART_NEUTRAL" => ChartTrend.Neutral,
            _ => null,
        };
        return new ChartRank(position, trend);
    }

    private static List<JsonNode> FlexColumns(JsonNode renderer)
    {
        List<JsonNode> columns = [];
        if (renderer.Get("flexColumns").AsArrayOrNull() is JsonArray flexCols)
        {
            foreach (JsonNode? col in flexCols)
            {
                if (col.Get("musicResponsiveListItemFlexColumnRenderer").Get("text") is JsonNode text)
                {
                    columns.Add(text);
                }
            }
        }

        return columns;
    }

    private static string? JoinRunText(List<JsonNode?> runs)
    {
        if (runs.Count == 0)
        {
            return null;
        }

        string joined = string.Concat(runs.Select(static r => r.Get("text").AsString()).Where(static s => s is not null));
        return joined.Length > 0 ? joined : null;
    }
}
