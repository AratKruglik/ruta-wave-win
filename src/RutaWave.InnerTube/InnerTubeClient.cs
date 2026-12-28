using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using RutaWave.Auth;
using RutaWave.Music.Catalog;
using RutaWave.Music.Library;
using RutaWave.Music.Lyrics;
using RutaWave.Music.Playback;
using RutaWave.Music.SharedKernel;

namespace RutaWave.InnerTube;

/// <summary>
/// Platform-neutral InnerTube API client.
/// Mutable state (<see cref="GuestVisitor"/> and <see cref="ClientVersion"/>) is guarded individually;
/// network calls never hold a lock.
/// </summary>
public sealed class InnerTubeClient : ICatalogRepository, ILibraryRepository, ILibraryEditing, IUpNextRepository, ILyricsRepository, IDisposable
{
    public const int MaxAttempts = 3;

    private readonly ISessionProvider _session;
    private readonly Func<HttpRequestMessage, CancellationToken, Task<(HttpStatusCode StatusCode, byte[] Body)>> _transport;
    private readonly HttpClient? _ownedHttpClient;
    private readonly TimeSpan _retryDelay;
    private readonly ClientVersion _clientVersion;
    private readonly GuestVisitor _guestVisitor;
    private readonly IInnerTubeLocaleProvider _localeProvider;
    private readonly TimeProvider _timeProvider;
    private readonly Func<string> _userAgentProvider;

    public InnerTubeClient(
        ISessionProvider session,
        ClientVersion? clientVersion = null,
        GuestVisitor? guestVisitor = null,
        IInnerTubeLocaleProvider? localeProvider = null,
        TimeProvider? timeProvider = null,
        Func<string>? userAgentProvider = null)
    {
        SocketsHttpHandler handler = new()
        {
            UseCookies = false,
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.All,
        };
        HttpClient httpClient = new(handler, disposeHandler: true);

        _ownedHttpClient = httpClient;
        _session = session;
        _transport = async (request, cancellationToken) =>
        {
            using HttpResponseMessage response = await httpClient
                .SendAsync(request, cancellationToken)
                .ConfigureAwait(false);
            byte[] body = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
            return (response.StatusCode, body);
        };
        _retryDelay = TimeSpan.FromMilliseconds(500);
        _clientVersion = clientVersion ?? ClientVersion.Shared;
        _guestVisitor = guestVisitor ?? GuestVisitor.Shared;
        _localeProvider = localeProvider ?? SystemInnerTubeLocaleProvider.Shared;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _userAgentProvider = userAgentProvider ?? (() => SignInRules.UserAgent);
    }

    public InnerTubeClient(
        ISessionProvider session,
        Func<HttpRequestMessage, CancellationToken, Task<(HttpStatusCode StatusCode, byte[] Body)>> transport,
        TimeSpan? retryDelay = null,
        ClientVersion? clientVersion = null,
        GuestVisitor? guestVisitor = null,
        IInnerTubeLocaleProvider? localeProvider = null,
        TimeProvider? timeProvider = null,
        Func<string>? userAgentProvider = null)
    {
        _session = session;
        _transport = transport;
        _retryDelay = retryDelay ?? TimeSpan.FromMilliseconds(500);
        _clientVersion = clientVersion ?? ClientVersion.Shared;
        _guestVisitor = guestVisitor ?? GuestVisitor.Shared;
        _localeProvider = localeProvider ?? SystemInnerTubeLocaleProvider.Shared;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _userAgentProvider = userAgentProvider ?? (() => SignInRules.UserAgent);
    }

    /// <summary>
    /// For calls that never read the session: <see cref="RefreshClientVersionAsync"/>,
    /// <see cref="ConnectAsGuestAsync"/>, <see cref="AccountMenuAsync"/>, <see cref="AccountSwitcherAsync"/>,
    /// and <see cref="TimedLyricsAsync"/>.
    /// </summary>
    public static InnerTubeClient Sessionless() => new(new NoSessionProvider());

    public void Dispose() => _ownedHttpClient?.Dispose();

    public async Task RefreshClientVersionAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using HttpRequestMessage request = InnerTubeRequest.MakePage(_userAgentProvider());
            byte[] data = await DataAsync(request, cancellationToken).ConfigureAwait(false);
            string html = Encoding.UTF8.GetString(data);
            _clientVersion.Accept(ClientVersion.ExtractFromPage(html));
        }
        catch (InnerTubeException)
        {
        }
    }

    public async Task<AccountInfo> AccountMenuAsync(
        IReadOnlyList<SessionCookie> cookies,
        string? pageId = null,
        CancellationToken cancellationToken = default)
    {
        JsonNode json = await PostAsync("account/account_menu", null, cookies, pageId, cancellationToken)
            .ConfigureAwait(false);
        return AccountInfoParser.ParseAccountMenu(json);
    }

    /// <summary>
    /// The personal profile and the brand accounts (channels) of the signed-in Google account.
    /// </summary>
    public async Task<AccountSwitcher> AccountSwitcherAsync(
        IReadOnlyList<SessionCookie> cookies,
        CancellationToken cancellationToken = default)
    {
        using HttpRequestMessage request = InnerTubeRequest.MakeGet(
            "/getAccountSwitcherEndpoint",
            cookies,
            _timeProvider.GetUtcNow(),
            _userAgentProvider());
        JsonNode json = await SendAsync(request, cancellationToken).ConfigureAwait(false);
        return AccountSwitcherParser.ParseAccountSwitcher(json);
    }

    public async Task ConnectAsGuestAsync(CancellationToken cancellationToken = default)
    {
        JsonNode json = await PostGuestAsync(
            "browse",
            new Dictionary<string, object?> { ["browseId"] = "FEmusic_home" },
            cancellationToken).ConfigureAwait(false);

        string? visitorData = json.Get("responseContext").Get("visitorData").AsString();
        if (GuestVisitor.Validated(visitorData) is null)
        {
            throw InnerTubeException.UnexpectedResponse();
        }
    }

    public Task<BrowsePage> HomeAsync(string? paramsValue = null, CancellationToken cancellationToken = default) =>
        BrowseAsync(new BrowseTarget(BrowseTarget.Home.BrowseId, paramsValue), cancellationToken);

    /// <summary>
    /// Not for entity pages: <c>MPREb_…</c> goes to album, <c>UC…</c> without params to artist and every <c>VL…</c> target to playlist.
    /// Artist "Show all" (<c>MPAD…</c>, <c>UC…</c> with params), the Related page and other section lists parse here.
    /// </summary>
    public async Task<BrowsePage> BrowseAsync(BrowseTarget target, CancellationToken cancellationToken = default)
    {
        Dictionary<string, object?> body = new() { ["browseId"] = target.BrowseId };
        if (target.Params is not null)
        {
            body["params"] = target.Params;
        }

        JsonNode json = await FetchAsync("browse", body, cancellationToken).ConfigureAwait(false);
        return BrowseParser.Parse(json);
    }

    /// <summary>
    /// A guest continuation works only while the guest visitor is unchanged; callers de-duplicate. After <see cref="ResetGuestVisitor"/> restart from page 1.
    /// </summary>
    public async Task<Page<Shelf>> BrowseContinuationAsync(string token, CancellationToken cancellationToken = default)
    {
        JsonNode json = await FetchAsync("browse", new Dictionary<string, object?> { ["continuation"] = token }, cancellationToken)
            .ConfigureAwait(false);
        return BrowseParser.Parse(json).Shelves;
    }

    /// <summary><c>MPREb_…</c>, with the optional <c>params</c> of an "Other versions" card.</summary>
    public async Task<AlbumPage> AlbumAsync(BrowseTarget target, CancellationToken cancellationToken = default)
    {
        JsonNode json = await FetchBrowseAsync(target, cancellationToken).ConfigureAwait(false);
        return AlbumParser.Parse(json);
    }

    /// <summary><c>UC…</c> without params. Also a podcast channel (user channel): no shuffle or radio, shelves of episode and podcast items.</summary>
    public async Task<ArtistPage> ArtistAsync(BrowseTarget target, CancellationToken cancellationToken = default)
    {
        JsonNode json = await FetchBrowseAsync(target, cancellationToken).ConfigureAwait(false);
        return ArtistParser.Parse(json);
    }

    /// <summary>
    /// Every <c>VL…</c> target, including <c>VLLM</c> and the <c>VLOLAK…</c> target of an artist's Top songs.
    /// Private, deleted and non-existent playlists throw <see cref="InnerTubeErrorKind.NotAvailable"/>.
    /// </summary>
    public async Task<PlaylistPage> PlaylistAsync(BrowseTarget target, CancellationToken cancellationToken = default)
    {
        JsonNode json = await FetchBrowseAsync(target, cancellationToken).ConfigureAwait(false);
        return PlaylistParser.Parse(json);
    }

    /// <summary>
    /// A guest continuation works only while the guest visitor is unchanged. Without the issuing visitor the server does not fail:
    /// it silently returns page 1 again. After <see cref="ResetGuestVisitor"/> reload page 1.
    /// </summary>
    public async Task<Page<Track>> PlaylistContinuationAsync(string token, CancellationToken cancellationToken = default)
    {
        JsonNode json = await FetchAsync("browse", new Dictionary<string, object?> { ["continuation"] = token }, cancellationToken)
            .ConfigureAwait(false);
        return PlaylistParser.ParsePlaylistContinuation(json);
    }

    /// <summary><c>MPSP…</c>. A private, deleted or non-existent show throws <see cref="InnerTubeErrorKind.NotAvailable"/>.</summary>
    public async Task<PodcastPage> PodcastAsync(BrowseTarget target, CancellationToken cancellationToken = default)
    {
        JsonNode json = await FetchBrowseAsync(target, cancellationToken).ConfigureAwait(false);
        return PodcastParser.Parse(json);
    }

    /// <summary>The same guest visitor caveat as <see cref="PlaylistContinuationAsync"/>: a stale token silently returns page 1 again.</summary>
    public async Task<Page<Episode>> PodcastContinuationAsync(string token, CancellationToken cancellationToken = default)
    {
        JsonNode json = await FetchAsync("browse", new Dictionary<string, object?> { ["continuation"] = token }, cancellationToken)
            .ConfigureAwait(false);
        return PodcastParser.ParseContinuation(json);
    }

    /// <summary>A guest gets an empty page.</summary>
    public async Task<LibraryPage> LibraryAsync(BrowseTarget target, CancellationToken cancellationToken = default)
    {
        JsonNode json = await FetchBrowseAsync(target, cancellationToken).ConfigureAwait(false);
        return LibraryParser.Parse(json);
    }

    /// <summary>The section in the order of a <see cref="LibrarySort"/>.</summary>
    public async Task<LibraryPage> LibraryReloadAsync(string token, CancellationToken cancellationToken = default)
    {
        JsonNode json = await FetchAsync("browse", new Dictionary<string, object?> { ["continuation"] = token }, cancellationToken)
            .ConfigureAwait(false);
        return LibraryParser.Parse(json);
    }

    public async Task<Page<MusicItem>> LibraryContinuationAsync(string token, CancellationToken cancellationToken = default)
    {
        JsonNode json = await FetchAsync("browse", new Dictionary<string, object?> { ["continuation"] = token }, cancellationToken)
            .ConfigureAwait(false);
        return LibraryParser.ParseContinuation(json);
    }

    /// <summary>
    /// The <c>guide</c> playlists, or the library playlists when the guide has none. Liked music is the entry with
    /// <c>BrowseId == BrowseTarget.LikedMusic.BrowseId</c>. A guest gets an empty list.
    /// </summary>
    public async Task<EquatableList<Playlist>> SidebarPlaylistsAsync(CancellationToken cancellationToken = default)
    {
        Credentials? credentials = await _session.CurrentCredentialsAsync(cancellationToken).ConfigureAwait(false);
        JsonNode guideJson = await FetchAsync("guide", new Dictionary<string, object?>(), credentials, cancellationToken)
            .ConfigureAwait(false);
        EquatableList<Playlist> playlists = GuideParser.Parse(guideJson);
        if (playlists.Count == 0)
        {
            LibraryPage library = LibraryParser.Parse(await FetchBrowseAsync(BrowseTarget.LikedPlaylists, credentials, cancellationToken).ConfigureAwait(false));
            playlists = new EquatableList<Playlist>(
                library.Items.Items.OfType<MusicItem.PlaylistItem>().Select(static item => item.Value));
        }

        return new EquatableList<Playlist>(
            playlists.Where(static playlist => playlist.BrowseId != BrowseTarget.EpisodesForLater.BrowseId));
    }

    public async Task<Page<Episode>> EpisodesForLaterAsync(CancellationToken cancellationToken = default)
    {
        JsonNode json = await FetchBrowseAsync(BrowseTarget.EpisodesForLater, cancellationToken).ConfigureAwait(false);
        return PlaylistParser.ParseEpisodesPlaylist(json);
    }

    /// <summary>The same stale-token caveat as <see cref="PlaylistContinuationAsync"/>: de-duplicate by <c>VideoId</c>.</summary>
    public async Task<Page<Episode>> EpisodesForLaterContinuationAsync(string token, CancellationToken cancellationToken = default)
    {
        JsonNode json = await FetchAsync("browse", new Dictionary<string, object?> { ["continuation"] = token }, cancellationToken)
            .ConfigureAwait(false);
        return PlaylistParser.ParseEpisodesContinuation(json);
    }

    public async Task<Page<Artist>> PodcastChannelsAsync(CancellationToken cancellationToken = default)
    {
        JsonNode json = await FetchBrowseAsync(BrowseTarget.PodcastChannels, cancellationToken).ConfigureAwait(false);
        return LibraryParser.ParsePodcastChannels(json);
    }

    public async Task<Page<Artist>> PodcastChannelsContinuationAsync(string token, CancellationToken cancellationToken = default)
    {
        JsonNode json = await FetchAsync("browse", new Dictionary<string, object?> { ["continuation"] = token }, cancellationToken)
            .ConfigureAwait(false);
        return LibraryParser.ParsePodcastChannelsContinuation(json);
    }

    /// <summary>A guest gets no days.</summary>
    public async Task<EquatableList<HistoryDay>> HistoryAsync(CancellationToken cancellationToken = default)
    {
        JsonNode json = await FetchBrowseAsync(BrowseTarget.History, cancellationToken).ConfigureAwait(false);
        return HistoryParser.Parse(json);
    }

    /// <summary>
    /// The bridge stays the source of truth for the live queue; this is for the initial display and chip switching.
    /// </summary>
    public async Task<WatchNext> WatchNextAsync(WatchTarget target, CancellationToken cancellationToken = default)
    {
        Dictionary<string, object?> body = [];
        if (target.VideoId is VideoId videoId)
        {
            body["videoId"] = videoId.RawValue;
        }

        if (target.PlaylistId is PlaylistId playlistId)
        {
            body["playlistId"] = playlistId.RawValue;
        }

        if (target.Params is not null)
        {
            body["params"] = target.Params;
        }

        JsonNode json = await FetchAsync("next", body, cancellationToken).ConfigureAwait(false);
        return WatchNextParser.Parse(json);
    }

    public async Task<Page<QueueItem>> WatchNextContinuationAsync(string token, CancellationToken cancellationToken = default)
    {
        JsonNode json = await FetchAsync("next", new Dictionary<string, object?> { ["continuation"] = token }, cancellationToken)
            .ConfigureAwait(false);
        return WatchNextParser.ParseContinuation(json);
    }

    /// <summary><see langword="null"/> is "Lyrics not available".</summary>
    public async Task<Lyrics?> LyricsAsync(string browseId, CancellationToken cancellationToken = default)
    {
        JsonNode json = await FetchAsync("browse", new Dictionary<string, object?> { ["browseId"] = browseId }, cancellationToken)
            .ConfigureAwait(false);
        return LyricsParser.Parse(json);
    }

    /// <summary>
    /// <see langword="null"/> is "no timed lyrics": none exist, or the lines carry no times.
    /// Always a guest request, so it never touches the visitor id or the session.
    /// </summary>
    public async Task<TimedLyrics?> TimedLyricsAsync(string browseId, CancellationToken cancellationToken = default)
    {
        using HttpRequestMessage request = InnerTubeRequest.MakeMobileGuest(
            "browse",
            new Dictionary<string, object?> { ["browseId"] = browseId },
            _localeProvider.GetCurrent());
        byte[] data = await DataAsync(request, cancellationToken).ConfigureAwait(false);
        return TimedLyricsParser.Parse(data);
    }

    private async Task<JsonNode> FetchBrowseAsync(BrowseTarget target, CancellationToken cancellationToken) =>
        await FetchBrowseAsync(
            target,
            await _session.CurrentCredentialsAsync(cancellationToken).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);

    private Task<JsonNode> FetchBrowseAsync(BrowseTarget target, Credentials? credentials, CancellationToken cancellationToken)
    {
        Dictionary<string, object?> body = new() { ["browseId"] = target.BrowseId };
        if (target.Params is not null)
        {
            body["params"] = target.Params;
        }

        return FetchAsync("browse", body, credentials, cancellationToken);
    }

    /// <summary>
    /// <paramref name="country"/> is a <see cref="ChartCountry.Code"/>. Without it the server picks the country from the caller's IP address.
    /// </summary>
    public async Task<ChartsPage> ChartsAsync(string? country = null, CancellationToken cancellationToken = default)
    {
        Dictionary<string, object?> body = new() { ["browseId"] = BrowseTarget.Charts.BrowseId };
        if (country is not null)
        {
            body["formData"] = new Dictionary<string, object?> { ["selectedValues"] = new[] { country } };
        }

        JsonNode json = await FetchAsync("browse", body, cancellationToken).ConfigureAwait(false);
        return ChartsParser.Parse(json);
    }

    public async Task<SearchResults> SearchAsync(string query, string? paramsValue = null, CancellationToken cancellationToken = default)
    {
        Dictionary<string, object?> body = new() { ["query"] = query };
        if (paramsValue is not null)
        {
            body["params"] = paramsValue;
        }

        JsonNode json = await FetchAsync("search", body, cancellationToken).ConfigureAwait(false);
        return SearchParser.Parse(json);
    }

    /// <summary>Filtered results only.</summary>
    public async Task<Page<MusicItem>> SearchContinuationAsync(string token, CancellationToken cancellationToken = default)
    {
        JsonNode json = await FetchAsync("search", new Dictionary<string, object?> { ["continuation"] = token }, cancellationToken)
            .ConfigureAwait(false);
        return SearchParser.Parse(json).Items;
    }

    public async Task<SearchSuggestions> SearchSuggestionsAsync(string input, CancellationToken cancellationToken = default)
    {
        JsonNode json = await FetchAsync("music/get_search_suggestions", new Dictionary<string, object?> { ["input"] = input }, cancellationToken)
            .ConfigureAwait(false);
        return SuggestionsParser.Parse(json);
    }

    public async Task RateVideoAsync(VideoId videoId, Rating rating, CancellationToken cancellationToken = default)
    {
        _ = await MutateAsync(
            rating.Endpoint(),
            new Dictionary<string, object?> { ["target"] = new Dictionary<string, string> { ["videoId"] = videoId.RawValue } },
            accepting: null,
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Throws <see cref="InnerTubeErrorKind.IdentityChanged"/> without sending when the session acts as another channel than <paramref name="pageId"/>.
    /// </summary>
    public async Task RateVideoAsync(VideoId videoId, Rating rating, string? pageId, CancellationToken cancellationToken = default)
    {
        _ = await MutateAsync(
            rating.Endpoint(),
            new Dictionary<string, object?> { ["target"] = new Dictionary<string, string> { ["videoId"] = videoId.RawValue } },
            accepting: credentials => credentials.PageId == pageId,
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Save to library is <see cref="Rating.Like"/>, remove from library is <see cref="Rating.Indifferent"/>. An album passes its audio playlist id.</summary>
    public async Task RatePlaylistAsync(string playlistId, Rating rating, CancellationToken cancellationToken = default)
    {
        string id = EditableId(playlistId);
        _ = await MutateAsync(
            rating.Endpoint(),
            new Dictionary<string, object?> { ["target"] = new Dictionary<string, string> { ["playlistId"] = id } },
            accepting: null,
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Returns the bare playlist id. Not retried: after a network failure reload the playlists instead of calling again.</summary>
    public async Task<PlaylistId> CreatePlaylistAsync(
        string title,
        string description = "",
        PlaylistPrivacy privacy = PlaylistPrivacy.Private,
        IReadOnlyList<VideoId>? videoIds = null,
        CancellationToken cancellationToken = default)
    {
        if (PlaylistEdit.ValidTitle(title) is not string validTitle)
        {
            throw InnerTubeException.InvalidArgument();
        }

        Dictionary<string, object?> body = new()
        {
            ["title"] = validTitle,
            ["description"] = description,
            ["privacyStatus"] = privacy.WireValue(),
        };
        if (videoIds is { Count: > 0 })
        {
            body["videoIds"] = videoIds.Select(static v => v.RawValue).ToArray();
        }

        byte[] data = await MutateAsync("playlist/create", body, accepting: null, cancellationToken).ConfigureAwait(false);
        JsonNode json = InnerTubeJson.ParseResponse(data);
        if (json.Get("playlistId").AsString() is not string rawId || !PlaylistId.TryCreate(rawId, out PlaylistId id))
        {
            throw InnerTubeException.UnexpectedResponse();
        }

        return id;
    }

    Task<PlaylistId> ILibraryEditing.CreatePlaylistAsync(
        string title,
        string description,
        PlaylistPrivacy privacy,
        IReadOnlyList<VideoId> videoIds,
        CancellationToken cancellationToken) =>
        CreatePlaylistAsync(title, description, privacy, videoIds, cancellationToken);

    public async Task DeletePlaylistAsync(string playlistId, CancellationToken cancellationToken = default)
    {
        string id = EditableId(playlistId);
        _ = await MutateAsync(
            "playlist/delete",
            new Dictionary<string, object?> { ["playlistId"] = id },
            accepting: null,
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// All edits go in one request, in order. The result lists the rows an <see cref="PlaylistEdit.Add"/> created; it is empty when the response has none.
    /// <c>playlistSetVideoId</c> values are only valid for the account that fetched the playlist.
    /// </summary>
    public async Task<IReadOnlyList<AddedPlaylistRow>> EditPlaylistAsync(
        string playlistId,
        IReadOnlyList<PlaylistEdit> edits,
        CancellationToken cancellationToken = default)
    {
        string id = EditableId(playlistId);
        if (edits.Count == 0 || !edits.All(static e => e.IsValid))
        {
            throw InnerTubeException.InvalidArgument();
        }

        Dictionary<string, object?> body = new()
        {
            ["playlistId"] = id,
            ["actions"] = edits.Select(static e => e.ToAction()).ToArray(),
        };
        byte[] data = await MutateAsync("browse/edit_playlist", body, accepting: null, cancellationToken).ConfigureAwait(false);
        JsonNode json = InnerTubeJson.ParseResponse(data);
        if (json.Get("status").AsString() != "STATUS_SUCCEEDED")
        {
            throw InnerTubeException.UnexpectedResponse();
        }

        return Mutations.ParseEditResponse(json);
    }

    /// <summary><paramref name="channelId"/> is the artist's <c>channelId</c>, never the page <c>browseId</c>.</summary>
    public async Task SetSubscribedAsync(bool subscribed, ChannelId channelId, CancellationToken cancellationToken = default)
    {
        _ = await MutateAsync(
            subscribed ? "subscription/subscribe" : "subscription/unsubscribe",
            new Dictionary<string, object?> { ["channelIds"] = new[] { channelId.RawValue } },
            accepting: null,
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Tokens are bound to the identity that fetched them: <paramref name="pageId"/> is that channel, <see langword="null"/> the personal profile.
    /// Throws <see cref="InnerTubeErrorKind.IdentityChanged"/> without sending when the session acts as another one.
    /// </summary>
    public async Task SendFeedbackAsync(IReadOnlyList<string> tokens, string? pageId, CancellationToken cancellationToken = default)
    {
        if (tokens.Count == 0 || tokens.Any(string.IsNullOrEmpty))
        {
            throw InnerTubeException.InvalidArgument();
        }

        byte[] data = await MutateAsync(
            "feedback",
            new Dictionary<string, object?> { ["feedbackTokens"] = tokens.ToArray() },
            accepting: credentials => credentials.PageId == pageId,
            cancellationToken).ConfigureAwait(false);
        JsonNode json = InnerTubeJson.ParseResponse(data);
        JsonArray? responses = json.Get("feedbackResponses").AsArrayOrNull();
        if (responses is null || responses.Count == 0 || !responses.All(static r => r.Get("isProcessed").AsBool() == true))
        {
            throw InnerTubeException.UnexpectedResponse();
        }
    }

    /// <summary>Drops <c>VL</c>. Liked music (<c>LM</c>) cannot be saved, deleted or edited.</summary>
    private static string EditableId(string playlistId)
    {
        string id = playlistId.StartsWith("VL", StringComparison.Ordinal) ? playlistId[2..] : playlistId;
        if (id.Length == 0 || id == "LM")
        {
            throw InnerTubeException.InvalidArgument();
        }

        return id;
    }

    public void ResetGuestVisitor() => _guestVisitor.Reset();

    internal async Task<JsonNode> PostAsync(
        string endpoint,
        IReadOnlyDictionary<string, object?>? body,
        IReadOnlyList<SessionCookie> cookies,
        string? pageId,
        CancellationToken cancellationToken = default)
    {
        using HttpRequestMessage request = InnerTubeRequest.Make(
            endpoint,
            body,
            cookies,
            pageId,
            _timeProvider.GetUtcNow(),
            _localeProvider.GetCurrent(),
            _userAgentProvider(),
            _clientVersion.Current);
        return await SendAsync(request, cancellationToken).ConfigureAwait(false);
    }

    internal async Task<JsonNode> PostGuestAsync(
        string endpoint,
        IReadOnlyDictionary<string, object?>? body = null,
        CancellationToken cancellationToken = default)
    {
        GuestVisitor.Snapshot snapshot = _guestVisitor.GetSnapshot();
        using HttpRequestMessage request = InnerTubeRequest.MakeGuest(
            endpoint,
            body,
            snapshot.Value,
            _localeProvider.GetCurrent(),
            _userAgentProvider(),
            _clientVersion.Current);
        JsonNode json = await SendAsync(request, cancellationToken).ConfigureAwait(false);
        string? visitorData = json.Get("responseContext").Get("visitorData").AsString();
        _guestVisitor.Accept(visitorData, snapshot.Generation);
        return json;
    }

    internal async Task<JsonNode> FetchAsync(
        string endpoint,
        IReadOnlyDictionary<string, object?>? body = null,
        CancellationToken cancellationToken = default) =>
        await FetchAsync(
            endpoint,
            body,
            await _session.CurrentCredentialsAsync(cancellationToken).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);

    internal async Task<JsonNode> FetchAsync(
        string endpoint,
        IReadOnlyDictionary<string, object?>? body,
        Credentials? credentials,
        CancellationToken cancellationToken)
    {
        if (credentials is null)
        {
            return await PostGuestAsync(endpoint, body, cancellationToken).ConfigureAwait(false);
        }

        try
        {
            return await PostAsync(endpoint, body, credentials.Cookies, credentials.PageId, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (InnerTubeException ex) when (ex.Kind == InnerTubeErrorKind.Unauthorized)
        {
            throw await RejectionAsync(credentials, cancellationToken).ConfigureAwait(false);
        }
    }

    // Never retried: a resend after a timeout can duplicate a playlist or flip a toggle back.
    internal async Task<byte[]> MutateAsync(
        string endpoint,
        IReadOnlyDictionary<string, object?>? body = null,
        Func<Credentials, bool>? accepting = null,
        CancellationToken cancellationToken = default)
    {
        Credentials? credentials = await _session.CurrentCredentialsAsync(cancellationToken).ConfigureAwait(false);
        if (credentials is null)
        {
            throw InnerTubeException.SignInRequired();
        }

        // Checked against the credentials this request is signed with, so no identity switch can slip in between.
        if (accepting is not null && !accepting(credentials))
        {
            throw InnerTubeException.IdentityChanged();
        }

        using HttpRequestMessage request = InnerTubeRequest.Make(
            endpoint,
            body,
            credentials.Cookies,
            credentials.PageId,
            _timeProvider.GetUtcNow(),
            _localeProvider.GetCurrent(),
            _userAgentProvider(),
            _clientVersion.Current);
        try
        {
            return await AttemptOnceAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (InnerTubeException ex) when (ex.Kind == InnerTubeErrorKind.Unauthorized)
        {
            throw await RejectionAsync(credentials, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<InnerTubeException> RejectionAsync(Credentials credentials, CancellationToken cancellationToken)
    {
        bool ended = await _session.ExpireSessionAsync(credentials.Cookies, cancellationToken).ConfigureAwait(false);
        return ended ? InnerTubeException.SessionEnded() : InnerTubeException.Unauthorized();
    }

    private async Task<JsonNode> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        byte[] body = await DataAsync(request, cancellationToken).ConfigureAwait(false);
        return InnerTubeJson.ParseResponse(body);
    }

    // Every attempt sends the identical request bytes and headers, so the visitor and signed headers stay fixed across retries.
    private async Task<byte[]> DataAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        byte[]? bodyBytes = request.Content is not null
            ? await request.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false)
            : null;

        int attempt = 1;
        while (true)
        {
            using HttpRequestMessage attemptRequest = InnerTubeRequest.Clone(request, bodyBytes);
            try
            {
                return await AttemptOnceAsync(attemptRequest, cancellationToken).ConfigureAwait(false);
            }
            catch (InnerTubeException ex) when (ex.IsTransient && attempt < MaxAttempts)
            {
                TimeSpan delay = _retryDelay * attempt;
                if (delay > TimeSpan.Zero)
                {
                    await Task.Delay(delay, _timeProvider, cancellationToken).ConfigureAwait(false);
                }

                attempt++;
            }
        }
    }

    private async Task<byte[]> AttemptOnceAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        HttpStatusCode statusCode;
        byte[] data;
        try
        {
            (statusCode, data) = await _transport(request, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or TimeoutException or TaskCanceledException)
        {
            throw InnerTubeException.Network(ex);
        }

        int status = (int)statusCode;
        if (status == 401)
        {
            throw InnerTubeException.Unauthorized();
        }

        if (status is < 200 or >= 300)
        {
            throw InnerTubeException.HttpStatus(status);
        }

        return data;
    }

    private sealed class NoSessionProvider : ISessionProvider
    {
        public Task<Credentials?> CurrentCredentialsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<Credentials?>(null);

        public Task<bool> ExpireSessionAsync(IReadOnlyList<SessionCookie> cookies, CancellationToken cancellationToken = default) =>
            Task.FromResult(false);
    }
}
