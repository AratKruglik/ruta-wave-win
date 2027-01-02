using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using RutaWave.Auth;
using RutaWave.Music.Playback;
using RutaWave.Music.SharedKernel;

namespace RutaWave.PlayerEngine;

/// <summary>
/// Platform-neutral player engine built on <see cref="IPlayerWebView"/>.
/// Ports the macOS <c>PlayerEngine</c> state machine (commit <c>d267d5c</c>) without any WebView2 dependency.
/// </summary>
public sealed class PlayerEngine : IPlayerPort, IDisposable
{
    private const int EventBufferCapacity = 64;

    private static readonly HttpClient HeadHttpClient = new(new SocketsHttpHandler
    {
        UseCookies = false,
        AllowAutoRedirect = true,
    })
    {
        Timeout = TimeSpan.FromSeconds(5),
    };

    private readonly IPlayerWebViewFactory _webViewFactory;
    private readonly Func<Uri, Task<bool>> _isReachable;
    private readonly TimeSpan _playerTimeout;
    private readonly TimeSpan _failedLoadRetryDelay;
    private readonly TimeProvider _timeProvider;
    private readonly Action<string>? _log;
    private readonly SynchronizationContext? _syncContext;
    private readonly ConcurrentDictionary<Guid, Channel<PlaybackEvent>> _subscribers = new();

    private IPlayerWebView? _webView;
    private SessionIdentity? _identity;
    private bool _isEphemeral = true;
    private string? _pageId;
    /// <summary>The list of the last load. Unlike that of <see cref="Target"/>, it outlives a crash.</summary>
    private PlaylistId? _loadedList;
    private CancellationTokenSource? _songTaskCts;
    private CancellationTokenSource? _watchdogCts;
    private long _loadGeneration;
    private long _sessionGeneration;
    private long? _committedAtTimestamp;
    private long? _lastPauseRequestTimestamp;
    private bool _disposed;

    public SongInfo? Song { get; private set; }
    public double Elapsed { get; private set; }
    public bool IsPaused { get; private set; } = true;
    public bool IsReady { get; private set; }
    public double Volume { get; private set; } = 1.0;
    public bool IsMuted { get; private set; }
    public LikeStatus Like { get; private set; } = LikeStatus.Indifferent;
    public RepeatMode RepeatMode { get; private set; } = RepeatMode.Off;
    public bool IsShuffled { get; private set; }
    public IReadOnlyList<QueueEntry> Queue { get; private set; } = [];
    internal int QueueOffset { get; set; }
    public bool IsAd { get; private set; }
    public bool IsBuffering
    {
        get;
        private set
        {
            if (field != value)
            {
                field = value;
                Emit(new PlaybackEvent.BufferingChanged(value));
            }
        }
    }

    /// <summary>Applies from the next song. Off (default) names the channel owner as the artist of a podcast episode, on names the show.</summary>
    public bool UsePodcastParticipantAsArtist { get; set; }

    /// <summary>Set by the app: the engine has no InnerTube dependency, so a like is written through this delegate.</summary>
    public Func<VideoId, LikeStatus, Task>? Rate { get; set; }

    internal bool IsEphemeral => _isEphemeral;
    internal string? PageId => _pageId;
    internal IPlayerWebView? WebView => _webView;

    internal (VideoId VideoId, PlaylistId? PlaylistId)? Target { get; set; }
    internal double Position { get; set; }
    internal int Attempts { get; set; }
    internal double? ResumeAt { get; set; }

    // Every page load brings back the volume the page's player bar stored, not the one set through the player.
    internal double? RequestedVolume { get; set; }
    internal IReadOnlyList<VideoId> ResumeQueue { get; set; } = [];

    /// <summary>Set by <see cref="Resume"/>: the track stays paused until the user starts it, even if the page starts it.</summary>
    internal bool HoldsPause { get; set; }

    /// <summary>A fresh document does not start by itself, so a load asks it to play once the page reports the song.</summary>
    internal bool StartsPlayback { get; set; }

    /// <summary>A navigation is under way, so reports of a song or of playing can only come from the page being replaced.</summary>
    internal bool AwaitsDocument { get; set; }

    internal object? AwaitedNavigation { get; set; }

    // InnerTube writes the like; the hidden page keeps reporting its stale status for that track.
    internal (VideoId VideoId, LikeStatus Status)? RatedLike { get; set; }

    /// <summary>The page's last report for a song that is not committed yet; applied when that song commits.</summary>
    internal (VideoId VideoId, LikeStatus Status)? PageLike { get; set; }

    internal bool HasWatchdog => _watchdogCts is not null;
    internal bool IsWatchdogCancelled => _watchdogCts is { IsCancellationRequested: true };
    internal bool HasCommittedAt => _committedAtTimestamp is not null;

    public PlayerEngine(
        IPlayerWebViewFactory webViewFactory,
        Func<Uri, Task<bool>>? isReachable = null,
        TimeSpan? playerTimeout = null,
        TimeSpan? failedLoadRetryDelay = null,
        TimeProvider? timeProvider = null,
        Action<string>? log = null)
    {
        _webViewFactory = webViewFactory ?? throw new ArgumentNullException(nameof(webViewFactory));
        _isReachable = isReachable ?? HeadCheckAsync;
        _playerTimeout = playerTimeout ?? PlayerRules.PlayerTimeout;
        _failedLoadRetryDelay = failedLoadRetryDelay ?? PlayerRules.FailedLoadRetryDelay;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _log = log;
        _syncContext = SynchronizationContext.Current;
    }

    public IAsyncEnumerable<PlaybackEvent> Events(CancellationToken cancellationToken = default)
    {
        if (_disposed)
        {
            return AsyncEnumerable.Empty<PlaybackEvent>();
        }

        Guid id = Guid.NewGuid();
        Channel<PlaybackEvent> channel = Channel.CreateBounded<PlaybackEvent>(new BoundedChannelOptions(EventBufferCapacity)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = false,
        });
        _subscribers[id] = channel;
        return ReadEventsAsync(id, channel, cancellationToken);
    }

    private async IAsyncEnumerable<PlaybackEvent> ReadEventsAsync(
        Guid id,
        Channel<PlaybackEvent> channel,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        try
        {
            await foreach (PlaybackEvent ev in channel.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            {
                yield return ev;
            }
        }
        finally
        {
            _subscribers.TryRemove(id, out _);
            channel.Writer.TryComplete();
        }
    }

    /// <summary>Starts or recreates the player for the given identity. Switching identity stops the old player first.</summary>
    public void Start(SessionIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(identity);
        if (_webView is not null && Equals(_identity, identity))
        {
            return;
        }

        Stop();

        bool ephemeral = !identity.IsSignedIn;
        string? pageId = identity is SessionIdentity.Channel channel ? channel.PageId : null;
        CreateWebView(identity);
        _identity = identity;
        _isEphemeral = ephemeral;
        _pageId = pageId;
    }

    /// <summary>Replaces only the web view, keeping the track, position and queue: <see cref="Stop"/> would drop them.</summary>
    public void Restart()
    {
        if (_webView is null || _identity is not { } identity)
        {
            return;
        }

        CloseWebView();
        CancelSongTask();
        CancelWatchdog();
        IsReady = false;
        AwaitsDocument = false;
        Attempts = 0;
        CreateWebView(identity);

        // No new snapshot: the crash already took one, and another would seek a track loaded since to the old position.
        if (Target is not null)
        {
            Reload();
        }
    }

    public void Stop()
    {
        CloseWebView();
        _identity = null;
        _isEphemeral = true;
        _pageId = null;

        CancelSongTask();
        CancelWatchdog();
        _sessionGeneration++;

        Target = null;
        _loadedList = null;
        ResumeAt = null;
        ResumeQueue = [];
        HoldsPause = false;
        StartsPlayback = false;
        AwaitsDocument = false;
        AwaitedNavigation = null;
        RatedLike = null;
        PageLike = null;
        _committedAtTimestamp = null;
        _lastPauseRequestTimestamp = null;
        Attempts = 0;
        Position = 0;
        IsReady = false;
        Song = null;
        Elapsed = 0;
        IsPaused = true;
        Volume = 1.0;
        IsMuted = false;
        Like = LikeStatus.Indifferent;
        RepeatMode = RepeatMode.Off;
        IsShuffled = false;
        Queue = [];
        QueueOffset = 0;
        IsAd = false;
        IsBuffering = false;
        Emit(new PlaybackEvent.Stopped());
    }

    public void Load(VideoId videoId, PlaylistId? playlistId)
    {
        if (_webView is not { } webView)
        {
            LogMessage("load ignored: player not started");
            return;
        }

        Uri? url = PlayerRules.LoadUrl(videoId, playlistId, signedIn: !_isEphemeral, pageId: _pageId);
        if (url is null)
        {
            LogMessage("load ignored: invalid id");
            return;
        }

        Target = (videoId, playlistId);
        _loadedList = playlistId;
        Attempts = 0;
        ResumeAt = null;
        ResumeQueue = [];
        HoldsPause = false;
        StartsPlayback = true;
        CancelSongTask();
        Navigate(url, webView);
    }

    /// <summary>Like <see cref="Load"/>, but the track stays paused at <paramref name="at"/> seconds instead of playing from the start.</summary>
    public void Resume(VideoId videoId, PlaylistId? playlistId, double at)
    {
        Load(videoId, playlistId);
        if (Target?.VideoId != videoId)
        {
            return;
        }

        if (double.IsFinite(at) && at > 0)
        {
            ResumeAt = at;
        }

        HoldsPause = true;
        StartsPlayback = false;
    }

    public void Send(PlayerCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        PlayerCommand effective = PlayerRules.PageCommand(command, IsPaused);
        switch (effective)
        {
            case PlayerCommand.Load load:
                Load(load.VideoId, load.PlaylistId);
                return;
            case PlayerCommand.SetLike setLike:
                SetLike(setLike.Status);
                return;
            case PlayerCommand.Resume resume:
                Resume(resume.VideoId, resume.PlaylistId, resume.At);
                return;
            case PlayerCommand.Recover:
                Recover();
                return;
            case PlayerCommand.Play:
                // The page that is up is the wrong one, or has not seeked yet.
                if (Target is not null && (!IsReady || AwaitsDocument || ResumeAt is not null))
                {
                    PlayWhenLoaded();
                    return;
                }

                HoldsPause = false;
                break;
            case PlayerCommand.Pause:
                // A load or a reload under way would otherwise sound once it lands.
                if (StartsPlayback || AwaitsDocument || !IsReady)
                {
                    StartsPlayback = false;
                    HoldsPause = true;
                }

                break;
            case PlayerCommand.Next or PlayerCommand.Previous or PlayerCommand.PlayQueueItem:
                HoldsPause = false;
                break;
            case PlayerCommand.SetVolume setVolume when double.IsFinite(setVolume.Level):
                RequestedVolume = Math.Clamp(setVolume.Level, 0.0, 1.0);
                break;
        }

        if (_webView is not { } webView
            || !IsReady
            || !string.Equals(webView.Url?.Host, PlayerRules.PlayerHost, StringComparison.OrdinalIgnoreCase))
        {
            LogMessage("command ignored: player not ready");
            return;
        }

        if (IsAd && PlayerRules.IsRefusedDuringAd(effective))
        {
            LogMessage("command ignored: ad is playing");
            return;
        }

        if (PlayerRules.BridgeCall(effective, Queue, QueueOffset) is not { } call)
        {
            LogMessage("command refused: invalid arguments");
            return;
        }

        if (effective is PlayerCommand.Pause)
        {
            _lastPauseRequestTimestamp = _timeProvider.GetTimestamp();
        }

        Run(call.Action, call.ArgsJson, webView);
    }

    private void PlayWhenLoaded()
    {
        StartsPlayback = true;
        if (ResumeAt is null)
        {
            HoldsPause = false;
        }

        // No watchdog with a target means recovery gave up, and nothing else would load the track again.
        if (_watchdogCts is null)
        {
            Attempts = 0;
            Reload();
        }
    }

    private void Run(string action, string argsJson, IPlayerWebView webView)
    {
        _ = RunCoreAsync(action, argsJson, webView);
    }

    private async Task RunCoreAsync(string action, string argsJson, IPlayerWebView webView)
    {
        try
        {
            bool accepted = await webView.RunAsync(action, argsJson);
            if (!accepted)
            {
                RunOnContext(() => LogMessage($"page refused {action}"));
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            RunOnContext(() => LogMessage($"page call {action} failed: {ex.GetType().Name}"));
        }
    }

    private void SetLike(LikeStatus status)
    {
        if (_isEphemeral || Rate is not { } rate || Song?.VideoId is not { } videoId)
        {
            Emit(new PlaybackEvent.Error(new PlayerError.SignInRequired()));
            return;
        }

        long sessionGeneration = _sessionGeneration;
        _ = RateCoreAsync(rate, videoId, status, sessionGeneration);
    }

    private async Task RateCoreAsync(Func<VideoId, LikeStatus, Task> rate, VideoId videoId, LikeStatus status, long sessionGeneration)
    {
        try
        {
            await rate(videoId, status);
            RunOnContext(() =>
            {
                if (_sessionGeneration != sessionGeneration)
                {
                    return;
                }

                RatedLike = (videoId, status);
                if (Song?.VideoId != videoId)
                {
                    return;
                }

                Like = status;
                Emit(new PlaybackEvent.LikeChanged(status));
            });
        }
        catch (Exception ex)
        {
            RunOnContext(() => LogMessage($"rate failed: {ex.GetType().Name}"));
        }
    }

    private void Navigate(Uri url, IPlayerWebView webView)
    {
        AwaitsDocument = true;
        AwaitedNavigation = webView.Navigate(url);
        CancelWatchdog();
        _loadGeneration++;
        long generation = _loadGeneration;
        CancellationTokenSource cts = new();
        _watchdogCts = cts;
        _ = RunWatchdogAsync(webView, generation, _playerTimeout, isRetryAfterFailure: false, cts.Token);
    }

    private async Task RunWatchdogAsync(
        IPlayerWebView webView,
        long generation,
        TimeSpan delay,
        bool isRetryAfterFailure,
        CancellationToken ct)
    {
        try
        {
            await Task.Delay(delay, _timeProvider, ct);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        RunOnContext(() =>
        {
            if (ct.IsCancellationRequested || !ReferenceEquals(_webView, webView) || _loadGeneration != generation)
            {
                return;
            }

            if (!isRetryAfterFailure)
            {
                Emit(new PlaybackEvent.Error(new PlayerError.PlayerTimeout()));
            }

            Reload();
        });
    }

    internal Uri? NextRecoveryUrl()
    {
        if (Attempts >= PlayerRules.MaxReloadAttempts || Target is not { } target)
        {
            LogMessage("recovery gave up");
            // The failed navigation's own watchdog would otherwise report a second error 15 s later.
            CancelWatchdog();
            AwaitsDocument = false;
            return null;
        }

        Attempts++;
        return PlayerRules.LoadUrl(target.VideoId, target.PlaylistId, signedIn: !_isEphemeral, pageId: _pageId);
    }

    /// <summary>A page that stalled and came back resumes on its own; one that gave up is reloaded where it was.</summary>
    private void Recover()
    {
        if (Target is null)
        {
            return;
        }

        if (_webView is { } webView
            && IsReady
            && string.Equals(webView.Url?.Host, PlayerRules.PlayerHost, StringComparison.OrdinalIgnoreCase))
        {
            Send(new PlayerCommand.Play());
        }
        else
        {
            PrepareRecovery();
            Reload();
        }
    }

    /// <summary>Not <see cref="Load"/>, which would drop the position and queue the reload restores.</summary>
    internal void PrepareRecovery()
    {
        SnapshotForRestore();
        Attempts = 0;
    }

    private void Reload()
    {
        if (_webView is not { } webView || NextRecoveryUrl() is not { } url)
        {
            return;
        }

        Navigate(url, webView);
    }

    internal PlaybackEvent? Handle(BridgeMessage message)
    {
        if (AwaitsDocument)
        {
            switch (message)
            {
                case BridgeMessage.Song:
                case BridgeMessage.Unavailable:
                case BridgeMessage.Playback { IsPaused: false }:
                    return null;
            }
        }

        switch (message)
        {
            case BridgeMessage.Ready:
            {
                IsReady = true;
                PlaybackEvent readyEvent = Emit(new PlaybackEvent.Ready());
                if (RequestedVolume is { } requested)
                {
                    Send(new PlayerCommand.SetVolume(requested));
                }

                if (HoldsPause)
                {
                    PauseHeldPlayback();
                }

                return readyEvent;
            }

            case BridgeMessage.Playback playback:
            {
                if (!playback.IsPaused && !HoldsPause && !IsAd)
                {
                    StartsPlayback = false;
                }

                if (HoldsPause)
                {
                    if (!playback.IsPaused)
                    {
                        PauseHeldPlayback();
                    }
                    else if (ResumeAt is null && !AwaitsDocument && Song?.VideoId == Target?.VideoId)
                    {
                        // The resumed track is committed, sought and paused: from here on the user decides.
                        HoldsPause = false;
                    }
                }

                if (playback.IsPaused)
                {
                    TimeSpan? sinceRequest = _lastPauseRequestTimestamp is { } last
                        ? _timeProvider.GetElapsedTime(last)
                        : null;
                    if (PlayerRules.IsSelfPause(playback.Elapsed, Song?.Duration ?? 0, sinceRequest))
                    {
                        LogMessage($"page paused itself at={playback.Elapsed} duration={Song?.Duration ?? 0}");
                    }
                }

                IsPaused = playback.IsPaused;
                Elapsed = playback.Elapsed;
                if (!IsAd)
                {
                    Position = playback.Elapsed;
                }

                return Emit(new PlaybackEvent.PlaybackChanged(playback.IsPaused, playback.Elapsed));
            }

            case BridgeMessage.Time time:
            {
                Elapsed = time.Elapsed;
                if (!IsAd)
                {
                    Position = time.Elapsed;
                }

                if (Attempts > 0
                    && ResumeAt is null
                    && _committedAtTimestamp is { } committed
                    && _timeProvider.GetElapsedTime(committed) >= PlayerRules.StablePlayback)
                {
                    Attempts = 0;
                }

                return Emit(new PlaybackEvent.TimeChanged(time.Elapsed));
            }

            case BridgeMessage.Volume vol:
            {
                Volume = vol.Level;
                IsMuted = vol.IsMuted;
                return Emit(new PlaybackEvent.VolumeChanged(vol.Level, vol.IsMuted));
            }

            case BridgeMessage.Like likeMsg:
            {
                if (likeMsg.VideoId is { } videoId && videoId != Song?.VideoId)
                {
                    PageLike = (videoId, likeMsg.Status);
                    return null;
                }

                LikeStatus status = RatedLike is { } rated && rated.VideoId == likeMsg.VideoId
                    ? rated.Status
                    : likeMsg.Status;

                // The page re-reports the like status on every ready and track change, not only when it changes.
                if (status == Like)
                {
                    return null;
                }

                Like = status;
                return Emit(new PlaybackEvent.LikeChanged(status));
            }

            case BridgeMessage.Repeat repeat:
            {
                RepeatMode = repeat.Mode;
                return Emit(new PlaybackEvent.RepeatChanged(repeat.Mode));
            }

            case BridgeMessage.Shuffle shuffle:
            {
                IsShuffled = shuffle.Enabled;
                return Emit(new PlaybackEvent.ShuffleChanged(shuffle.Enabled));
            }

            case BridgeMessage.Queue queueMsg:
            {
                Queue = queueMsg.Items;
                QueueOffset = queueMsg.Offset;
                return Emit(new PlaybackEvent.QueueChanged(new EquatableList<QueueEntry>(queueMsg.Items)));
            }

            case BridgeMessage.Ad ad:
            {
                IsAd = ad.Playing;
                return Emit(new PlaybackEvent.AdChanged(ad.Playing));
            }

            case BridgeMessage.Buffering buffering:
            {
                IsBuffering = buffering.IsBuffering;
                return null;
            }

            case BridgeMessage.Unavailable unavailable:
            {
                StartsPlayback = false;
                _watchdogCts?.Cancel();
                return Emit(new PlaybackEvent.Error(new PlayerError.Unavailable(unavailable.VideoId)));
            }

            case BridgeMessage.Song songMsg:
            {
                if (StartsPlayback && IsPaused && !HoldsPause && ResumeAt is null && songMsg.Info.VideoId == Target?.VideoId)
                {
                    Send(new PlayerCommand.Play());
                }

                if (songMsg.Info.VideoId == Song?.VideoId && ResumeAt is null)
                {
                    // Reloading the current track: the player is up, so the load is done even though the song is unchanged.
                    // The attempt count stays: the page reports the same song several times, which would undo the crash-loop cap.
                    _watchdogCts?.Cancel();
                    return null;
                }

                CancelSongTask();
                CancellationTokenSource cts = new();
                _songTaskCts = cts;
                _ = ResolveAndCommitSongAsync(songMsg.Info, songMsg.ArtworkWithQuery, cts.Token);
                return null;
            }

            default:
                return null;
        }
    }

    private async Task ResolveAndCommitSongAsync(SongInfo incoming, Uri? artworkWithQuery, CancellationToken ct)
    {
        Uri? artwork;
        try
        {
            artwork = await PlayerRules.ResolveArtworkAsync(incoming.ArtworkUrl, artworkWithQuery, _isReachable);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            RunOnContext(() => LogMessage($"artwork check failed: {ex.GetType().Name}"));
            artwork = artworkWithQuery;
        }

        RunOnContext(() =>
        {
            if (ct.IsCancellationRequested)
            {
                return;
            }

            Commit(incoming with { ArtworkUrl = artwork, Elapsed = 0, IsPaused = IsPaused });
        });
    }

    private void PauseHeldPlayback()
    {
        if (_webView is not { } webView || !IsReady)
        {
            return;
        }

        if (PlayerRules.BridgeCall(new PlayerCommand.Pause(), Queue) is not { } call)
        {
            return;
        }

        LogMessage("pause reason=resume-hold");
        _lastPauseRequestTimestamp = _timeProvider.GetTimestamp();
        Run(call.Action, call.ArgsJson, webView);
    }

    internal void Commit(SongInfo newSong)
    {
        // YouTube leaves the list out of the address it reports to a guest. Until the next load the page plays the list it was given.
        newSong = newSong with { PlaylistId = newSong.PlaylistId ?? _loadedList };
        Song = newSong;
        Elapsed = 0;
        _committedAtTimestamp = _timeProvider.GetTimestamp();
        _watchdogCts?.Cancel();

        if (ResumeAt is { } resume)
        {
            ResumeAt = null;
            if (newSong.VideoId == Target?.VideoId)
            {
                Send(new PlayerCommand.Seek(resume));
                // Only now, so nothing sounds from 0:00.
                if (StartsPlayback)
                {
                    Send(new PlayerCommand.Play());
                }
            }

            if (ResumeQueue.Count > 0 && _webView is { } webView && IsReady)
            {
                string argsJson = BridgeJson.Append(ResumeQueue);
                Run("append", argsJson, webView);
            }

            ResumeQueue = [];
        }
        else
        {
            Attempts = 0;
        }

        Target = (newSong.VideoId, newSong.PlaylistId);
        Emit(new PlaybackEvent.SongChanged(newSong));

        LikeStatus status = LikeStatus.Indifferent;
        if (RatedLike is { } rated && rated.VideoId == newSong.VideoId)
        {
            status = rated.Status;
        }
        else if (PageLike is { } page && page.VideoId == newSong.VideoId)
        {
            status = page.Status;
        }

        PageLike = null;
        if (status != Like)
        {
            Like = status;
            Emit(new PlaybackEvent.LikeChanged(status));
        }
    }

    internal void NavigationCommitted(object? navigation = null)
    {
        if (ReferenceEquals(navigation, AwaitedNavigation))
        {
            AwaitsDocument = false;
        }

        IsReady = false;
        IsBuffering = false;
        ClearAd();
    }

    // A new document starts with bridge.js `adShowing = false` and posts only edges, so an ad cut off by a load never ends.
    private void ClearAd()
    {
        if (!IsAd)
        {
            return;
        }

        IsAd = false;
        Emit(new PlaybackEvent.AdChanged(false));
    }

    internal void ContentProcessTerminated()
    {
        LogMessage("web content process terminated");
        IsReady = false;
        SnapshotForRestore();
        ClearAd();
        IsBuffering = false;
        Emit(new PlaybackEvent.Error(new PlayerError.ContentProcessCrashed()));
        Reload();
    }

    /// <summary>A crash before the previous restore committed would see the reloaded page's position and queue, not the user's.</summary>
    internal void SnapshotForRestore()
    {
        if (ResumeAt is not null)
        {
            return;
        }

        StartsPlayback = !IsPaused && !HoldsPause;
        ResumeAt = Position;
        ResumeQueue = PlayerRules.UpcomingVideoIds(Queue);
        // The tail is re-added by hand, so reloading the playlist as well would put its tracks ahead of the user's queue.
        if (ResumeQueue.Count > 0 && Target is { } target)
        {
            Target = (target.VideoId, null);
        }
    }

    internal void NavigationFailed(WebViewNavigationFailedEventArgs error)
    {
        // Loading over an unfinished load reports the older one as cancelled, after the flag was set for the newer.
        if (ReferenceEquals(error.Navigation, AwaitedNavigation) && !error.IsCancelled)
        {
            AwaitsDocument = false;
        }

        if (PlayerRules.IsIgnorableNavigationError(error))
        {
            return;
        }

        LogMessage("navigation failed");
        Emit(new PlaybackEvent.Error(new PlayerError.PageLoadFailed()));

        if (_webView is not { } webView)
        {
            return;
        }

        CancelWatchdog();
        long generation = _loadGeneration;
        CancellationTokenSource cts = new();
        _watchdogCts = cts;
        _ = RunWatchdogAsync(webView, generation, _failedLoadRetryDelay, isRetryAfterFailure: true, cts.Token);
    }

    private void OnMessageReceived(object? sender, WebViewMessageEventArgs e)
    {
        if (!PlayerRules.IsTrustedMessage(e.IsMainFrame, e.Scheme, e.Host, e.Port))
        {
            return;
        }

        if (BridgeMessage.Decode(e.Body, UsePodcastParticipantAsArtist) is not { } decoded)
        {
            return;
        }

        _ = Handle(decoded);
    }

    private void OnNavigationCommitted(object? sender, object? navigation) => NavigationCommitted(navigation);

    private void OnNavigationFailed(object? sender, WebViewNavigationFailedEventArgs e) => NavigationFailed(e);

    private void OnProcessCrashed(object? sender, EventArgs e) => ContentProcessTerminated();

    private void CreateWebView(SessionIdentity identity)
    {
        IPlayerWebView view = _webViewFactory.Create(identity);
        Attach(view);
        _webView = view;
    }

    private void CloseWebView()
    {
        if (_webView is null)
        {
            return;
        }

        Detach(_webView);
        _webView.StopLoading();
        _webView.Dispose();
        _webView = null;
    }

    private void Attach(IPlayerWebView view)
    {
        view.MessageReceived += OnMessageReceived;
        view.NavigationCommitted += OnNavigationCommitted;
        view.NavigationFailed += OnNavigationFailed;
        view.ProcessCrashed += OnProcessCrashed;
    }

    private void Detach(IPlayerWebView view)
    {
        view.MessageReceived -= OnMessageReceived;
        view.NavigationCommitted -= OnNavigationCommitted;
        view.NavigationFailed -= OnNavigationFailed;
        view.ProcessCrashed -= OnProcessCrashed;
    }

    private PlaybackEvent Emit(PlaybackEvent ev)
    {
        foreach (Channel<PlaybackEvent> channel in _subscribers.Values)
        {
            channel.Writer.TryWrite(ev);
        }

        return ev;
    }

    private void CancelSongTask()
    {
        _songTaskCts?.Cancel();
        _songTaskCts?.Dispose();
        _songTaskCts = null;
    }

    // Not for a load that finished: that one only cancels, because no watchdog at all tells Play that recovery gave up.
    private void CancelWatchdog()
    {
        _watchdogCts?.Cancel();
        _watchdogCts?.Dispose();
        _watchdogCts = null;
    }

    private void RunOnContext(Action action)
    {
        if (_disposed)
        {
            return;
        }

        if (_syncContext is not null && SynchronizationContext.Current != _syncContext)
        {
            _syncContext.Post(_ =>
            {
                if (!_disposed)
                {
                    action();
                }
            }, null);
        }
        else
        {
            action();
        }
    }

    private void LogMessage(string message) => _log?.Invoke(message);

    private static async Task<bool> HeadCheckAsync(Uri url)
    {
        try
        {
            using HttpRequestMessage request = new(HttpMethod.Head, url);
            using HttpResponseMessage response = await HeadHttpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead)
                .ConfigureAwait(false);
            return response.StatusCode == System.Net.HttpStatusCode.OK;
        }
        catch
        {
            return false;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Stop();
        foreach (Channel<PlaybackEvent> channel in _subscribers.Values)
        {
            channel.Writer.TryComplete();
        }

        _subscribers.Clear();
    }
}
