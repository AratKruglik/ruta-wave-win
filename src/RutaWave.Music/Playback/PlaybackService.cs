using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;

namespace RutaWave.Music.Playback;

/// <summary>
/// Runs playback on top of the player: brings the last session back, keeps the user's volume, repeat and shuffle
/// across player reloads, skips unavailable tracks, turns catalog items into something the player can load, and edits
/// the queue within the rules of <see cref="PlaybackSession"/>.
/// </summary>
/// <remarks>Single-threaded by contract (the UI thread). Timers go through <see cref="TimeProvider"/>.</remarks>
public sealed class PlaybackService : IDisposable
{
    private static readonly TimeSpan RecoverCooldown = TimeSpan.FromSeconds(30);

    private sealed class PendingQueueChange(
        int id,
        Func<IReadOnlyList<QueueEntry>, bool> isApplied,
        Action<IReadOnlyList<QueueEntry>> onApplied)
    {
        public int Id { get; } = id;
        public Func<IReadOnlyList<QueueEntry>, bool> IsApplied { get; } = isApplied;
        public Action<IReadOnlyList<QueueEntry>> OnApplied { get; } = onApplied;
    }

    private enum CallPauseKind
    {
        None,
        /// <summary>The call paused this playing track.</summary>
        Playing,
        /// <summary>The call holds a start that was on its way.</summary>
        Start,
    }

    private readonly IPlaybackSettings _settings;
    private readonly ICatalogRepository? _catalog;
    private readonly Func<WatchTarget, Task<IReadOnlyList<VideoId>>>? _upNext;
    private readonly TimeProvider _timeProvider;
    private readonly SynchronizationContext? _syncContext;
    private readonly TimeSpan _confirmationWindow;
    private readonly TimeSpan _silentStartLimit;

    private ITimer? _silentStartTimer;
    private PendingQueueChange? _pendingQueueChange;
    private ITimer? _pendingQueueTimer;
    private int _pendingQueueCounter;

    /// <summary>Bumps on every account switch, so a collection resolved for the old account is not queued.</summary>
    private int _generation;

    private bool _resumesOnReconnect;
    private long? _lastRecoverAt;
    private CancellationTokenSource? _playCts;
    private VideoId? _skipVideoId;
    private ITimer? _skipTimer;
    private int _unavailableStreak;
    private bool _syncsRepeat;
    private bool _syncsShuffle;
    private bool _restoresVolume;
    private bool _hasResumed;

    /// <summary>The command given before the first player start: a <see cref="PlayerCommand.Load"/>, or <see cref="PlayerCommand.Play"/> for the restored track.</summary>
    private PlayerCommand? _earlyStart;

    /// <summary>The track the player was told to load and has not confirmed yet.</summary>
    private VideoId? _loadingId;

    /// <summary>Told to start, and no sound reported yet.</summary>
    private bool _awaitsSound;

    /// <summary>A load cancelled or restored paused: finding it unavailable must not skip on into sound.</summary>
    private VideoId? _silencedId;

    /// <summary>Non-none means the pause is ours and nothing since has been the user's doing.</summary>
    private CallPauseKind _callPause;
    private VideoId? _callPausedVideoId;

    /// <summary>A call started with the feature on; the page may start playing mid-call (a track loading) even if nothing played when it began.</summary>
    private bool _holdsForCall;
    private bool _lastCallWatch;

    /// <summary>The position a resumed track is being brought back to; positions are not saved until the player reaches it.</summary>
    private LastPlayback? _resumeTarget;
    private bool _disposed;

    public IPlayerPort Player { get; }
    public Action<PlaybackNotice>? OnNotice { get; set; }

    /// <summary>Tells whether something needs the call monitor's fallback poll: playback is running or starting, or a call's hold is on.</summary>
    public Action<bool>? OnCallWatchChanged { get; set; }

    /// <summary>A track load was asked for, by the user or by the fetch that found it.</summary>
    public Action? OnLoad { get; set; }

    /// <summary>Reports <see cref="IsStartHeld"/> after each operation that can change it; repeats are possible.</summary>
    public Action<bool>? OnStartHeldChanged { get; set; }

    public PlaybackService(
        IPlayerPort player,
        IPlaybackSettings settings,
        ICatalogRepository? catalog,
        Func<WatchTarget, Task<IReadOnlyList<VideoId>>>? upNext,
        TimeSpan? confirmationWindow = null,
        TimeSpan? silentStartLimit = null,
        TimeProvider? timeProvider = null)
    {
        Player = player;
        _settings = settings;
        _catalog = catalog;
        _upNext = upNext;
        _confirmationWindow = confirmationWindow ?? TimeSpan.FromSeconds(4);
        _silentStartLimit = silentStartLimit ?? TimeSpan.FromSeconds(20);
        _timeProvider = timeProvider ?? TimeProvider.System;
        _syncContext = SynchronizationContext.Current;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        CancelPlayTask();
        CancelSkip();
        ClearPendingQueueChange();
        CancelSilentStart();
    }

    /// <summary>Call once before forwarding the player's events.</summary>
    public void Start() => Player.Send(new PlayerCommand.SetVolume(_settings.Volume));

    /// <summary>A start was asked for and nothing has confirmed or dropped it.</summary>
    public bool IsStartWaiting => _earlyStart is not null || _playCts is not null || _loadingId is not null;

    /// <summary>Whether Play now would start a track that is not up yet.</summary>
    public bool CanStartWaitingTrack =>
        WaitsForFirstStart
            ? _settings.ResumeOnStart && _settings.LastPlayback is not null
            : (_loadingId ?? _silencedId) is not null && (Player.Song is null || !Player.IsReady);

    /// <summary>A call is holding back a start the user asked for.</summary>
    public bool IsStartHeld => _callPause == CallPauseKind.Start;

    // A restored or cancelled load is silenced, so a call must not take it for a start.
    private bool IsStartOnItsWay =>
        _earlyStart is not null || _playCts is not null || _awaitsSound || (_loadingId is not null && _loadingId != _silencedId);

    // Not `_hasResumed` alone: a player that is already up (UI-test fixtures) never has a session resumed.
    private bool WaitsForFirstStart => !_hasResumed && !Player.IsReady;

    public void Handle(PlaybackEvent @event)
    {
        switch (@event)
        {
            case PlaybackEvent.Ready:
                _syncsRepeat = true;
                _syncsShuffle = true;
                _restoresVolume = false;
                HoldCallPause();
                break;

            case PlaybackEvent.RepeatChanged repeatChanged when _syncsRepeat:
                _syncsRepeat = false;
                int steps = PlaybackRules.RepeatSteps(repeatChanged.Mode, _settings.PlaybackRepeat);
                for (int i = 0; i < steps; i++)
                {
                    Player.Send(new PlayerCommand.CycleRepeat());
                }

                break;

            case PlaybackEvent.ShuffleChanged shuffleChanged when _syncsShuffle:
                _syncsShuffle = false;
                if (shuffleChanged.IsShuffled != _settings.Shuffle)
                {
                    Player.Send(new PlayerCommand.ToggleShuffle());
                }

                break;

            case PlaybackEvent.VolumeChanged volumeChanged when volumeChanged.IsMuted != _settings.IsMuted:
                Player.Send(_settings.IsMuted ? new PlayerCommand.Mute() : new PlayerCommand.Unmute());
                break;

            case PlaybackEvent.VolumeChanged volumeChanged when !volumeChanged.IsMuted && _restoresVolume:
                _restoresVolume = false;
                if (volumeChanged.Volume != _settings.Volume)
                {
                    Player.Send(new PlayerCommand.SetVolume(_settings.Volume));
                }

                break;

            case PlaybackEvent.SongChanged songChanged:
                SongInfo song = songChanged.Song;
                _loadingId = null;
                if (_awaitsSound)
                {
                    LimitSilentStart();
                }

                if (song.VideoId != _silencedId)
                {
                    _silencedId = null;
                }

                RememberTrack(song);
                if (_settings.IsMuted)
                {
                    Player.Send(new PlayerCommand.Mute());
                }

                _unavailableStreak = 0;
                if (_skipVideoId != song.VideoId)
                {
                    CancelSkip();
                }

                break;

            case PlaybackEvent.TimeChanged timeChanged:
                // A track that follows a pre-roll ad may report no playing state of its own.
                if (_loadingId is null && !Player.IsPaused && !Player.IsAd)
                {
                    _awaitsSound = false;
                }

                RememberPosition(timeChanged.Elapsed, force: false);
                break;

            case PlaybackEvent.PlaybackChanged playbackChanged:
                if (!playbackChanged.IsPaused && !Player.IsAd)
                {
                    _awaitsSound = false;
                }

                // Reloading the current track reports no new song.
                if (!playbackChanged.IsPaused && Player.Song?.VideoId == _loadingId)
                {
                    _loadingId = null;
                }

                if (playbackChanged.IsPaused)
                {
                    RememberPosition(playbackChanged.Elapsed, force: true);
                }
                else
                {
                    HoldCallPause();
                }

                break;

            case PlaybackEvent.Error { PlayerError: PlayerError.Unavailable unavailable }:
                bool wasHeld = IsStartHeld;
                _loadingId = null;
                _awaitsSound = false;
                // The report may be about an older load while the held pick is still being fetched.
                if (wasHeld && _playCts is null && _earlyStart is null)
                {
                    ClearCallPause();
                }

                _unavailableStreak++;
                // With the resume off the call may be over, and a skip would start music.
                if (unavailable.VideoId != _silencedId && !wasHeld)
                {
                    ScheduleSkip(unavailable.VideoId);
                }

                break;

            case PlaybackEvent.QueueChanged queueChanged:
                if (_pendingQueueChange is { } pending && pending.IsApplied(queueChanged.Queue))
                {
                    ClearPendingQueueChange();
                    pending.OnApplied(queueChanged.Queue);
                }

                break;
        }

        // With the resume off, a held start that has landed is just a paused track.
        if (IsStartHeld && !_holdsForCall && !IsStartWaiting)
        {
            ClearCallPause();
        }

        UpdateCallWatch();
    }

    public void Perform(PlayerCommand command)
    {
        if (command is PlayerCommand.Next or PlayerCommand.Previous or PlayerCommand.PlayQueueItem && !Player.IsReady)
        {
            return;
        }

        bool wasHeld = IsStartHeld;
        CancelSkip();

        if (command is not (PlayerCommand.Play or PlayerCommand.Pause or PlayerCommand.TogglePlay))
        {
            _resumeTarget = null;
        }

        switch (command)
        {
            case PlayerCommand.Load:
                DropStart();
                break;

            case PlayerCommand.Pause:
                AbandonStart();
                _resumesOnReconnect = false;
                break;
        }

        if (command is PlayerCommand.Play or PlayerCommand.Pause or PlayerCommand.TogglePlay
            or PlayerCommand.Next or PlayerCommand.Previous or PlayerCommand.Load
            or PlayerCommand.Resume or PlayerCommand.PlayQueueItem)
        {
            EndCallHold();
        }

        if (wasHeld)
        {
            switch (command)
            {
                case PlayerCommand.Play or PlayerCommand.TogglePlay:
                    StartHeld();
                    UpdateCallWatch();
                    return;

                case PlayerCommand.Next or PlayerCommand.Previous or PlayerCommand.PlayQueueItem:
                    StartHeld();
                    break;
            }
        }

        if (command is PlayerCommand.Load)
        {
            Load(command);
            return;
        }

        if (WaitsForFirstStart)
        {
            switch (command)
            {
                case PlayerCommand.Play:
                    RememberEarlyPlay();
                    break;

                case PlayerCommand.TogglePlay:
                    if (_earlyStart is not null || _playCts is not null)
                    {
                        DropStart();
                    }
                    else
                    {
                        RememberEarlyPlay();
                    }

                    break;

                case PlayerCommand.Pause:
                    break;

                default:
                    Player.Send(command);
                    break;
            }
        }
        else
        {
            Send(command);
        }

        UpdateCallWatch();
    }

    /// <summary>The part of a load that is not the user acting, so a call's hold stays.</summary>
    private void Load(PlayerCommand command)
    {
        CancelSkip();
        _resumeTarget = null;
        if (WaitsForFirstStart)
        {
            _earlyStart = command;
        }
        else
        {
            Send(command);
        }

        OnLoad?.Invoke();
        UpdateCallWatch();
    }

    private void EndCallHold()
    {
        ClearCallPause();
        _holdsForCall = false;
    }

    private void ClearCallPause()
    {
        _callPause = CallPauseKind.None;
        _callPausedVideoId = null;
    }

    private void StartHeld()
    {
        ClearCallPause();
        // A start still being fetched or remembered plays when it lands; Play now would start the earlier track.
        if (_playCts is null && _earlyStart is null)
        {
            Send(new PlayerCommand.Play());
            // The song may be confirmed already; until it sounds, another call must hold it again.
            _awaitsSound = true;
            LimitSilentStart();
        }
    }

    /// <summary>A start that stays silent this long is given up, so a later call cannot start it.</summary>
    private void LimitSilentStart()
    {
        CancelSilentStart();
        _silentStartTimer = CreateOneShotTimer(_silentStartLimit, () => _silentStartTimer, () =>
        {
            _silentStartTimer?.Dispose();
            _silentStartTimer = null;
            // A track still loading has the model's start limit.
            if (_loadingId is not null)
            {
                return;
            }

            _awaitsSound = false;
            UpdateCallWatch();
        });
    }

    private void CancelSilentStart()
    {
        _silentStartTimer?.Dispose();
        _silentStartTimer = null;
    }

    private void RememberEarlyPlay()
    {
        if (_earlyStart is null && _playCts is null && CanStartWaitingTrack)
        {
            _earlyStart = new PlayerCommand.Play();
        }
    }

    private void Send(PlayerCommand command)
    {
        switch (command)
        {
            case PlayerCommand.Load load:
                _loadingId = load.VideoId;
                _awaitsSound = !IsStartHeld;
                _silencedId = null;
                break;

            case PlayerCommand.Resume resume:
                _loadingId = resume.VideoId;
                _awaitsSound = false;
                _silencedId = resume.VideoId;
                break;

            case PlayerCommand.Play:
                // Asking again after a timeout waits, and can time out, like the first time.
                if (CanStartWaitingTrack)
                {
                    _loadingId ??= _silencedId;
                }

                _silencedId = null;
                if (_loadingId is not null)
                {
                    _awaitsSound = true;
                }

                break;

            case PlayerCommand.TogglePlay when Player.IsPaused:
            case PlayerCommand.Next:
            case PlayerCommand.Previous:
            case PlayerCommand.PlayQueueItem:
                _silencedId = null;
                break;

            case PlayerCommand.TogglePlay:
                _awaitsSound = false;
                break;
        }

        Player.Send(command);
        if (command is PlayerCommand.Load && IsStartHeld)
        {
            Player.Send(new PlayerCommand.Pause());
        }
    }

    private void CancelPlayTask()
    {
        if (_playCts is null)
        {
            return;
        }

        _playCts.Cancel();
        _playCts.Dispose();
        _playCts = null;
    }

    private void DropStart()
    {
        CancelPlayTask();
        _earlyStart = null;
    }

    private void AbandonStart()
    {
        DropStart();
        _silencedId = _loadingId ?? _silencedId;
        _awaitsSound = false;
    }

    /// <summary>
    /// The start took too long: whatever is still on its way must not sound later.
    /// Returns <see langword="false"/> when the page is already playing for the load, so nothing failed.
    /// </summary>
    public bool StartTimedOut()
    {
        bool fetching = _playCts is not null;
        if (!fetching && _loadingId is not null && !_awaitsSound && !Player.IsPaused)
        {
            _loadingId = null;
            return false;
        }

        AbandonStart();
        _loadingId = null;
        ClearCallPause();
        // A fetch paused any older load when it began, so the track still playing is left alone.
        if (!fetching)
        {
            // Not Perform: this is not the user acting, so a call's hold stays.
            CancelSkip();
            _resumesOnReconnect = false;
            if (!WaitsForFirstStart)
            {
                Player.Send(new PlayerCommand.Pause());
            }
        }

        UpdateCallWatch();
        return true;
    }

    /// <summary>Newest wins: the older fetch is dropped and the older load must not sound while the new one is fetched.</summary>
    private void BeginFetch()
    {
        AbandonStart();
        if (_loadingId is not null)
        {
            Player.Send(new PlayerCommand.Pause());
        }
    }

    // Calls

    public void CallChanged(bool isInCall)
    {
        if (isInCall)
        {
            _holdsForCall = _settings.PauseDuringCalls;
            if (_settings.PauseDuringCalls)
            {
                PauseForCall();
            }
        }
        else
        {
            _holdsForCall = false;
            switch (_callPause)
            {
                case CallPauseKind.Playing:
                    VideoId? pausedId = _callPausedVideoId;
                    ClearCallPause();
                    if (_settings.PauseDuringCalls && _settings.ResumeAfterCall
                        && Player.Song?.VideoId == pausedId && Player.IsPaused)
                    {
                        Player.Send(new PlayerCommand.Play());
                    }

                    break;

                case CallPauseKind.Start:
                    if (_settings.PauseDuringCalls && _settings.ResumeAfterCall)
                    {
                        StartHeld();
                    }
                    else if (!IsStartWaiting)
                    {
                        ClearCallPause();
                    }

                    break;
            }
        }

        UpdateCallWatch();
    }

    private void PauseForCall()
    {
        if (IsStartOnItsWay)
        {
            _callPause = CallPauseKind.Start;
            _callPausedVideoId = null;
            _awaitsSound = false;
        }
        else if (Player.Song is { } song && !Player.IsPaused)
        {
            // A cancelled reload leaves the old playing state behind: pause, but do not resume it.
            if (_loadingId is null)
            {
                _callPause = CallPauseKind.Playing;
                _callPausedVideoId = song.VideoId;
            }
        }
        else
        {
            return;
        }

        if (!WaitsForFirstStart)
        {
            Player.Send(new PlayerCommand.Pause());
        }
    }

    /// <summary>The page can start playing by itself mid-call (a reload, a track loading); the pause is ours to keep.</summary>
    private void HoldCallPause()
    {
        if (!_holdsForCall || !_settings.PauseDuringCalls)
        {
            return;
        }

        Player.Send(new PlayerCommand.Pause());
    }

    /// <summary>The pause stays; only the resume is dropped.</summary>
    public void CancelCallResume()
    {
        // No call-end signal follows once the feature is off, so a held start is dropped.
        if (IsStartHeld)
        {
            AbandonStart();
            _loadingId = null;
        }

        ClearCallPause();
        // The monitor reports no call end once the feature is off; with only the exceptions changed the call may go on.
        if (!_settings.PauseDuringCalls)
        {
            _holdsForCall = false;
        }

        UpdateCallWatch();
    }

    private void UpdateCallWatch()
    {
        OnStartHeldChanged?.Invoke(IsStartHeld);
        bool needed = (Player.Song is not null && !Player.IsPaused)
            || _callPause != CallPauseKind.None
            || _holdsForCall
            || IsStartOnItsWay;
        if (needed == _lastCallWatch)
        {
            return;
        }

        _lastCallWatch = needed;
        OnCallWatchChanged?.Invoke(needed);
    }

    // Session

    /// <summary>Brings back the last session's track, paused where it was. Only the first player start of a launch does this.</summary>
    public void ResumeLastSession()
    {
        if (_hasResumed)
        {
            return;
        }

        _hasResumed = true;
        PlayerCommand? early = _earlyStart;
        _earlyStart = null;
        // Not Perform: a call that began after the click keeps its hold.
        if (early is PlayerCommand.Load)
        {
            Send(early);
            UpdateCallWatch();
            return;
        }

        if (_playCts is not null || !_settings.ResumeOnStart || Player.Song is not null || _settings.LastPlayback is not { } last)
        {
            return;
        }

        _resumeTarget = last;
        Send(new PlayerCommand.Resume(last.VideoId, last.PlaylistId, last.Elapsed));
        if (early is PlayerCommand.Play && !IsStartHeld)
        {
            Send(new PlayerCommand.Play());
        }

        UpdateCallWatch();
    }

    /// <summary>Saves the position as it is now, for quitting.</summary>
    public void SavePosition() => RememberPosition(Player.Elapsed, force: true);

    /// <summary>The track to resume and a pending collection play belong to the account that started them.</summary>
    public void ResetSession()
    {
        _settings.LastPlayback = null;
        DropStart();
        _loadingId = null;
        _silencedId = null;
        _awaitsSound = false;
        // The held start belongs to the old account and has no song id to check it by.
        ClearCallPause();
        _resumesOnReconnect = false;
        ClearPendingQueueChange();
        _generation++;
        UpdateCallWatch();
    }

    /// <summary>Playback that was running when the network dropped is reloaded where it was once the network is back.</summary>
    public void NetworkChanged(bool isOnline)
    {
        if (!isOnline)
        {
            _resumesOnReconnect = Player.Song is not null && !Player.IsPaused;
        }
        else if (_resumesOnReconnect)
        {
            _resumesOnReconnect = false;
            long instant = _timeProvider.GetTimestamp();
            if (Player.IsPaused || (_lastRecoverAt.HasValue && _timeProvider.GetElapsedTime(_lastRecoverAt.Value, instant) < RecoverCooldown))
            {
                return;
            }

            _lastRecoverAt = instant;
            Player.Send(new PlayerCommand.Recover());
        }
    }

    private void RememberTrack(SongInfo song)
    {
        if (_resumeTarget is { } target && target.VideoId != song.VideoId)
        {
            _resumeTarget = null;
        }

        LastPlayback? previous = _settings.LastPlayback;
        double elapsed = previous is not null && previous.VideoId == song.VideoId ? previous.Elapsed : 0;
        _settings.LastPlayback = new LastPlayback(song.VideoId, song.PlaylistId, elapsed);
    }

    private void RememberPosition(double elapsed, bool force)
    {
        if (Player.IsAd || !double.IsFinite(elapsed) || Player.Song is not { } song
            || _settings.LastPlayback is not { } last || last.VideoId != song.VideoId)
        {
            return;
        }

        if (_resumeTarget is { } target)
        {
            // The page starts every load at 0 before the seek lands; saving that would lose the position.
            if (Math.Abs(elapsed - target.Elapsed) >= PlaybackRules.ResumeTolerance)
            {
                return;
            }

            _resumeTarget = null;
        }

        if (!force && Math.Abs(elapsed - last.Elapsed) < PlaybackRules.PositionSaveInterval)
        {
            return;
        }

        _settings.LastPlayback = last with { Elapsed = elapsed };
    }

    // Unavailable tracks

    private void ScheduleSkip(VideoId videoId)
    {
        CancelSkip();
        if (_unavailableStreak >= Player.Queue.Count
            || !PlaybackRules.ShouldSkipUnavailable(Player.Queue, Player.RepeatMode))
        {
            return;
        }

        _skipVideoId = videoId;
        _skipTimer = CreateOneShotTimer(PlaybackRules.UnavailableSkipDelay, () => _skipTimer, () =>
        {
            _skipTimer?.Dispose();
            _skipTimer = null;
            _skipVideoId = null;
            // A skip scheduled before the call must not start music in it.
            if (_holdsForCall && _settings.PauseDuringCalls)
            {
                return;
            }

            Player.Send(new PlayerCommand.Next());
        });
    }

    private void CancelSkip()
    {
        _skipTimer?.Dispose();
        _skipTimer = null;
        _skipVideoId = null;
    }

    // Settings the user changes

    public void SetVolume(double level)
    {
        if (level > 0 && Player.IsMuted)
        {
            if (Player.IsReady)
            {
                _settings.IsMuted = false;
            }

            Player.Send(new PlayerCommand.Unmute());
        }

        Player.Send(new PlayerCommand.SetVolume(level));
        if (Player.IsReady)
        {
            _settings.Volume = level;
        }
    }

    public void AdjustVolume(int steps) => SetVolume(PlaybackRules.Volume(Player.Volume, steps));

    public void ToggleMute()
    {
        if (Player.IsMuted)
        {
            _restoresVolume = true;
        }

        if (Player.IsReady)
        {
            _settings.IsMuted = !Player.IsMuted;
        }

        Player.Send(new PlayerCommand.ToggleMute());
    }

    public void CycleRepeat()
    {
        if (Player.IsReady)
        {
            _settings.PlaybackRepeat = PlaybackRules.NextRepeat(Player.RepeatMode);
        }

        Player.Send(new PlayerCommand.CycleRepeat());
    }

    public void ToggleShuffle()
    {
        if (Player.IsReady)
        {
            _settings.Shuffle = !Player.IsShuffled;
        }

        Player.Send(new PlayerCommand.ToggleShuffle());
    }

    // Starting playback

    public void Play(Track track)
    {
        if (!track.IsAvailable)
        {
            return;
        }

        // A load without a playlist leaves Up next with one row: the rest stays in the page's hidden autoplay tail.
        Perform(new PlayerCommand.Load(track.VideoId, track.PlaylistId ?? MixOf(track.VideoId)));
    }

    /// <summary>Plays without a playlist, as the site's own episode row does.</summary>
    public void Play(Episode episode)
    {
        if (!episode.IsAvailable)
        {
            return;
        }

        Perform(new PlayerCommand.Load(episode.VideoId, null));
    }

    /// <summary>Albums and playlists; a track goes through <see cref="Play(Track)"/>.</summary>
    public void Play(MusicItem item)
    {
        switch (item)
        {
            case MusicItem.TrackItem track:
                Play(track.Value);
                break;

            case MusicItem.EpisodeItem episode:
                Play(episode.Value);
                break;

            case MusicItem.PodcastItem podcast:
                PlayLatest(podcast.Value);
                break;

            case MusicItem.AlbumItem album:
                Play(album.Value.PlayTarget);
                break;

            case MusicItem.PlaylistItem playlist:
                Play(playlist.Value.PlayTarget ?? TargetOfPlaylist(playlist.Value.BrowseId));
                break;
        }
    }

    // The show's playlist target cannot start it: the up-next request drops every episode row. One page request finds the first episode.
    private void PlayLatest(Podcast podcast)
    {
        EndCallHold();
        try
        {
            BeginFetch();
            if (_catalog is null)
            {
                return;
            }

            CancellationTokenSource cts = new();
            _playCts = cts;
            _ = PlayLatestAsync(podcast, cts);
        }
        finally
        {
            UpdateCallWatch();
        }
    }

    private async Task PlayLatestAsync(Podcast podcast, CancellationTokenSource cts)
    {
        await Task.Yield();
        if (cts.IsCancellationRequested || _disposed)
        {
            return;
        }

        PodcastPage? page = null;
        try
        {
            page = await _catalog!.PodcastAsync(new BrowseTarget(podcast.BrowseId), cts.Token);
        }
        catch
        {
            // Ignored: null page triggers FetchFailed below.
        }

        if (cts.IsCancellationRequested || _disposed)
        {
            return;
        }

        ClearPlayCts(cts);
        Episode? episode = page?.Episodes.Items.FirstOrDefault(static e => e.IsAvailable);
        if (episode is null)
        {
            FetchFailed();
            return;
        }

        Load(new PlayerCommand.Load(episode.VideoId, null));
    }

    /// <summary>A playlist-only target has no first track yet; one <c>next</c> request finds it. The latest request wins.</summary>
    public void Play(WatchTarget? target)
    {
        EndCallHold();
        StartTarget(target);
    }

    // Also a fetch's second stage, which must not end a call's hold.
    private void StartTarget(WatchTarget? target)
    {
        DropStart();
        try
        {
            if (target is null)
            {
                FetchFailed();
                return;
            }

            if (target.VideoId is { } videoId)
            {
                Load(new PlayerCommand.Load(videoId, target.PlaylistId));
                return;
            }

            BeginFetch();
            CancellationTokenSource cts = new();
            _playCts = cts;
            _ = StartPlaylistAsync(target, cts);
        }
        finally
        {
            UpdateCallWatch();
        }
    }

    private async Task StartPlaylistAsync(WatchTarget target, CancellationTokenSource cts)
    {
        await Task.Yield();
        if (cts.IsCancellationRequested || _disposed)
        {
            return;
        }

        VideoId? first = null;
        try
        {
            IReadOnlyList<VideoId> ids = await UpNextIdsAsync(target);
            if (ids.Count > 0)
            {
                first = ids[0];
            }
        }
        catch
        {
            // Ignored: null first triggers FetchFailed below.
        }

        if (cts.IsCancellationRequested || _disposed)
        {
            return;
        }

        ClearPlayCts(cts);
        if (first is null)
        {
            FetchFailed();
            return;
        }

        Load(new PlayerCommand.Load(first.Value, target.PlaylistId));
    }

    private void ClearPlayCts(CancellationTokenSource cts)
    {
        if (ReferenceEquals(_playCts, cts))
        {
            _playCts = null;
        }

        cts.Dispose();
    }

    private void FetchFailed()
    {
        ClearCallPause();
        OnNotice?.Invoke(new PlaybackNotice.CannotPlay());
        UpdateCallWatch();
    }

    public void StartRadio(Track track)
    {
        if (!track.IsAvailable)
        {
            return;
        }

        Perform(new PlayerCommand.Load(track.VideoId, MixOf(track.VideoId)));
    }

    // shortcut: RDAMVM{videoId} is the community-known mix id, seen working live but in no fixture; parse watchEndpoint params if it fails.
    private static PlaylistId? MixOf(VideoId videoId) =>
        PlaylistId.TryCreate("RDAMVM" + videoId.RawValue, out PlaylistId id) ? id : null;

    public void StartRadio(MusicItem item)
    {
        switch (item)
        {
            case MusicItem.TrackItem track:
                StartRadio(track.Value);
                break;

            // shortcut: RDAMPL{playlistId} is the community-known playlist radio id, unverified against a fixture; fetch the page header's radio target if starts fail.
            case MusicItem.AlbumItem album:
                WatchTarget? albumRadio = album.Value.PlayTarget?.PlaylistId is { } albumPlaylistId
                    && PlaylistId.TryCreate("RDAMPL" + albumPlaylistId.RawValue, out PlaylistId radioId)
                    ? new WatchTarget(PlaylistId: radioId)
                    : null;
                Play(albumRadio);
                break;

            case MusicItem.PlaylistItem playlist:
                WatchTarget? playlistRadio = PlaylistId.TryCreate(
                    "RDAMPL" + RemovePrefix(playlist.Value.BrowseId, "VL"), out PlaylistId plRadioId)
                    ? new WatchTarget(PlaylistId: plRadioId)
                    : null;
                Play(playlistRadio);
                break;

            case MusicItem.ArtistItem artist:
                PlayFetched(artist.Value.BrowseId, item, radio: true);
                break;
        }
    }

    /// <summary>A card has no shuffle target, so one page request finds the header's.</summary>
    public void Shuffle(MusicItem item)
    {
        switch (item)
        {
            case MusicItem.AlbumItem album:
                PlayFetched(album.Value.BrowseId, item, radio: false);
                break;

            case MusicItem.PlaylistItem playlist:
                PlayFetched(playlist.Value.BrowseId, item, radio: false);
                break;

            case MusicItem.ArtistItem artist:
                PlayFetched(artist.Value.BrowseId, item, radio: false);
                break;
        }
    }

    /// <summary>The video ids the player would queue for <paramref name="target"/>, first page only.</summary>
    public async Task<IReadOnlyList<VideoId>> UpNextIdsAsync(WatchTarget target) =>
        _upNext is not null ? await _upNext(target) : [];

    /// <summary>A playlist card without its own play target plays the playlist itself.</summary>
    public static WatchTarget TargetOfPlaylist(string browseId) =>
        new(PlaylistId: PlaylistId.TryCreate(RemovePrefix(browseId, "VL"), out PlaylistId id) ? id : null);

    private void PlayFetched(string browseId, MusicItem item, bool radio)
    {
        EndCallHold();
        try
        {
            BeginFetch();
            if (_catalog is null)
            {
                return;
            }

            CancellationTokenSource cts = new();
            _playCts = cts;
            _ = PlayFetchedAsync(browseId, item, radio, cts);
        }
        finally
        {
            UpdateCallWatch();
        }
    }

    private async Task PlayFetchedAsync(string browseId, MusicItem item, bool radio, CancellationTokenSource cts)
    {
        await Task.Yield();
        if (cts.IsCancellationRequested || _disposed)
        {
            return;
        }

        WatchTarget? resolved = null;
        try
        {
            BrowseTarget target = new(browseId);
            switch (item)
            {
                case MusicItem.ArtistItem:
                    ArtistPage artistPage = await _catalog!.ArtistAsync(target, cts.Token);
                    resolved = radio ? artistPage.Radio : artistPage.Shuffle;
                    break;

                case MusicItem.AlbumItem:
                    PageHeader albumHeader = (await _catalog!.AlbumAsync(target, cts.Token)).Header;
                    resolved = radio ? albumHeader.Radio : albumHeader.Shuffle ?? albumHeader.Play;
                    break;

                default:
                    PageHeader playlistHeader = (await _catalog!.PlaylistAsync(target, cts.Token)).Header;
                    resolved = radio ? playlistHeader.Radio : playlistHeader.Shuffle ?? playlistHeader.Play;
                    break;
            }
        }
        catch
        {
            // Ignored: null resolved triggers FetchFailed in StartTarget.
        }

        if (cts.IsCancellationRequested || _disposed)
        {
            return;
        }

        ClearPlayCts(cts);
        StartTarget(resolved);
    }

    // Queue

    public PlaybackSession Session => new(Player);

    public void Jump(int index)
    {
        if (!Session.CanEdit)
        {
            return;
        }

        Perform(new PlayerCommand.PlayQueueItem(index));
    }

    public void Enqueue(IReadOnlyList<VideoId> videoIds, bool playNext)
    {
        if (videoIds.Count == 0)
        {
            return;
        }

        int total = videoIds.Count;
        IReadOnlyList<VideoId>? batch = Session.Enqueueable(videoIds);
        if (batch is null)
        {
            OnNotice?.Invoke(new PlaybackNotice.CannotEnqueue());
            return;
        }

        int before = Player.Queue.Count;
        ExpectQueueChange(
            items => items.Count == before + batch.Count,
            _ => OnNotice?.Invoke(new PlaybackNotice.Enqueued(
                playNext, batch.Count, total, EnqueueStep(batch, playNext))));
        Perform(new PlayerCommand.Enqueue(new EquatableList<VideoId>([.. batch]), playNext));
    }

    public void Enqueue(MusicItem item, bool playNext)
    {
        switch (item)
        {
            case MusicItem.TrackItem track:
                if (!track.Value.IsAvailable)
                {
                    return;
                }

                Enqueue([track.Value.VideoId], playNext);
                break;

            case MusicItem.AlbumItem album:
                EnqueueCollection(album.Value.PlayTarget, playNext);
                break;

            case MusicItem.PlaylistItem playlist:
                EnqueueCollection(playlist.Value.PlayTarget ?? TargetOfPlaylist(playlist.Value.BrowseId), playNext);
                break;
        }
    }

    // shortcut: only the first `next` page (about 25-50 ids) is queued; fetch every page to queue a whole playlist.
    /// <summary>Queues <paramref name="after"/> and then each collection's songs as one batch, so there is one notice and one Undo.</summary>
    public void EnqueueCollection(IReadOnlyList<WatchTarget> targets, IReadOnlyList<VideoId>? after = null, bool playNext = false)
    {
        _ = EnqueueCollectionAsync(targets, after ?? [], playNext);
    }

    private async Task EnqueueCollectionAsync(IReadOnlyList<WatchTarget> targets, IReadOnlyList<VideoId> after, bool playNext)
    {
        await Task.Yield();
        if (_disposed)
        {
            return;
        }

        int captured = _generation;
        List<VideoId> batch = [.. after];
        try
        {
            foreach (WatchTarget target in targets)
            {
                IReadOnlyList<VideoId> resolved = await UpNextIdsAsync(target);
                if (_generation != captured || _disposed)
                {
                    return;
                }

                batch.AddRange(resolved);
            }
        }
        catch (Exception ex)
        {
            if (_generation != captured || _disposed || ex.GetRemoteFailure() == RemoteFailure.SessionEnded)
            {
                return;
            }

            OnNotice?.Invoke(new PlaybackNotice.CannotEnqueue());
            return;
        }

        if (batch.Count == 0)
        {
            OnNotice?.Invoke(new PlaybackNotice.CannotEnqueue());
            return;
        }

        Enqueue(batch, playNext);
    }

    private void EnqueueCollection(WatchTarget? target, bool playNext)
    {
        if (target is null)
        {
            OnNotice?.Invoke(new PlaybackNotice.CannotEnqueue());
            return;
        }

        EnqueueCollection([target], playNext: playNext);
    }

    public void RemoveQueueItems(IReadOnlyList<int> indexes)
    {
        if (indexes.Count == 1)
        {
            RemoveQueueItem(indexes[0]);
            return;
        }

        IReadOnlyList<int> removals = Session.Removals(indexes);
        if (removals.Count == 0)
        {
            return;
        }

        int before = Player.Queue.Count;
        ExpectQueueChange(
            items => items.Count == before - removals.Count,
            _ => OnNotice?.Invoke(new PlaybackNotice.Removed(removals.Count)));
        foreach (int index in removals)
        {
            Player.Send(new PlayerCommand.RemoveQueueItem(index));
        }
    }

    public void RemoveQueueItem(int index)
    {
        if (!Session.CanRemove(index))
        {
            return;
        }

        QueueEntry removed = Player.Queue[index];
        int before = Player.Queue.Count;
        ExpectQueueChange(
            items => items.Count == before - 1,
            _ => OnNotice?.Invoke(new PlaybackNotice.RemovedOne(RemoveStep(removed.VideoId, index))));
        Player.Send(new PlayerCommand.RemoveQueueItem(index));
    }

    public void MoveQueueItem(int from, int to)
    {
        IReadOnlyList<QueueEntry> queue = Player.Queue;
        if (!Session.CanMove(from, to))
        {
            return;
        }

        QueueEntry moved = queue[from];
        QueueEntry[] snapshot = [.. queue];
        ExpectQueueChange(
            items => to >= 0 && to < items.Count && items[to].VideoId == moved.VideoId && !items.SequenceEqual(snapshot),
            _ => OnNotice?.Invoke(new PlaybackNotice.Moved(MoveStep(to, from, moved.VideoId))));
        Player.Send(new PlayerCommand.MoveQueueItem(from, to));
    }

    public void PlayNext(int queueIndex)
    {
        int? destination = Session.PlayNextDestination(queueIndex);
        if (destination is null)
        {
            return;
        }

        MoveQueueItem(queueIndex, destination.Value);
    }

    /// <summary>Restarts the playing track with another radio filter.</summary>
    public void SelectUpNext(WatchTarget target)
    {
        if (!Session.CanEdit || Player.Song is not { } song)
        {
            return;
        }

        Perform(new PlayerCommand.Load(song.VideoId, target.PlaylistId));
    }

    private UndoStep EnqueueStep(IReadOnlyList<VideoId> videoIds, bool playNext) => new(() =>
    {
        IReadOnlyList<int> rows = Session.RowsAdded(videoIds, playNext);
        if (rows.Count == 0)
        {
            return null;
        }

        foreach (int index in rows)
        {
            Player.Send(new PlayerCommand.RemoveQueueItem(index));
        }

        return new UndoStep(() =>
        {
            IReadOnlyList<VideoId>? batch = Session.Enqueueable(videoIds);
            if (batch is null)
            {
                return null;
            }

            Perform(new PlayerCommand.Enqueue(new EquatableList<VideoId>([.. batch]), playNext));
            return EnqueueStep(batch, playNext);
        });
    });

    // The page has no insert-at-index, so Undo appends the track and moves it back once the append is confirmed.
    private UndoStep RemoveStep(VideoId videoId, int index) => new(() =>
    {
        int before = Player.Queue.Count;
        ExpectQueueChange(
            items => items.Count == before + 1 && items[^1].VideoId == videoId,
            items =>
            {
                if (index < items.Count - 1)
                {
                    Player.Send(new PlayerCommand.MoveQueueItem(items.Count - 1, index));
                }
            });
        Player.Send(new PlayerCommand.Enqueue(new EquatableList<VideoId>([videoId]), false));
        return new UndoStep(() =>
        {
            if (!Session.CanRemove(index) || Player.Queue[index].VideoId != videoId)
            {
                return null;
            }

            Player.Send(new PlayerCommand.RemoveQueueItem(index));
            return RemoveStep(videoId, index);
        });
    });

    private UndoStep MoveStep(int from, int to, VideoId videoId) => new(() =>
    {
        if (!Session.CanMove(from, to) || Player.Queue[from].VideoId != videoId)
        {
            return null;
        }

        Player.Send(new PlayerCommand.MoveQueueItem(from, to));
        return MoveStep(to, from, videoId);
    });

    // shortcut: one pending confirmation at a time, so a second queue Undo within the window can leave a restored row at the end; keep a list keyed by id if that matters.
    private void ExpectQueueChange(
        Func<IReadOnlyList<QueueEntry>, bool> isApplied,
        Action<IReadOnlyList<QueueEntry>> onApplied)
    {
        ClearPendingQueueChange();
        _pendingQueueCounter++;
        int id = _pendingQueueCounter;
        _pendingQueueChange = new PendingQueueChange(id, isApplied, onApplied);
        _pendingQueueTimer = CreateOneShotTimer(_confirmationWindow, () => _pendingQueueTimer, () =>
        {
            _pendingQueueTimer?.Dispose();
            _pendingQueueTimer = null;
            if (_pendingQueueChange?.Id == id)
            {
                _pendingQueueChange = null;
            }
        });
    }

    private void ClearPendingQueueChange()
    {
        _pendingQueueTimer?.Dispose();
        _pendingQueueTimer = null;
        _pendingQueueChange = null;
    }

    private ITimer CreateOneShotTimer(TimeSpan delay, Func<ITimer?> current, Action callback)
    {
        ITimer? timer = null;
        void Run()
        {
            // Disposing a timer does not recall a callback already posted: one cancelled or replaced since must not act.
            if (!_disposed && ReferenceEquals(current(), timer))
            {
                callback();
            }
        }

        timer = _timeProvider.CreateTimer(_ =>
        {
            if (_syncContext is not null && SynchronizationContext.Current != _syncContext)
            {
                _syncContext.Post(_ => Run(), null);
            }
            else
            {
                Run();
            }
        }, state: null, dueTime: delay, period: Timeout.InfiniteTimeSpan);
        return timer;
    }

    private static string RemovePrefix(string value, string prefix) =>
        value.StartsWith(prefix, StringComparison.Ordinal) ? value[prefix.Length..] : value;
}
