using CommunityToolkit.Mvvm.ComponentModel;
using RutaWave.Music.Catalog;
using RutaWave.Music.Library;
using RutaWave.Music.Playback;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Localization;
using RutaWave.Presentation.Navigation;
using RutaWave.Presentation.Shell;
using RutaWave.Presentation.Theme;

namespace RutaWave.Presentation.NowPlaying;

/// <summary>
/// The playing track and everything that controls it. Port of the macOS <c>NowPlayingModel</c>; created and used on the
/// UI thread. The player only reports events, so this class mirrors what its views read and raises
/// <c>PropertyChanged</c> for what differs after each one.
/// </summary>
public sealed partial class NowPlayingViewModel : ObservableObject, IDisposable
{
    private static readonly (string Name, Func<NowPlayingViewModel, object?> Read)[] Observed =
    [
        (nameof(Song), m => m.Song),
        (nameof(Elapsed), m => m.Elapsed),
        (nameof(Volume), m => m.Volume),
        (nameof(IsMuted), m => m.IsMuted),
        (nameof(RepeatMode), m => m.RepeatMode),
        (nameof(IsShuffled), m => m.IsShuffled),
        (nameof(IsAd), m => m.IsAd),
        (nameof(Details), m => m.Details),
        (nameof(CurrentDetails), m => m.CurrentDetails),
        (nameof(DetailsFailed), m => m.DetailsFailed),
        (nameof(IsLyricsUnavailable), m => m.IsLyricsUnavailable),
        (nameof(QueueInfo), m => m.QueueInfo),
        (nameof(QueueSongs), m => m.Player.Queue),
        (nameof(CanEditQueue), m => m.CanEditQueue),
        (nameof(PendingItem), m => m.PendingItem),
        (nameof(IsStarting), m => m.IsStarting),
        (nameof(IsStartHeld), m => m.IsStartHeld),
        (nameof(ShowsSpinner), m => m.ShowsSpinner),
        (nameof(ShowsPlay), m => m.ShowsPlay),
        (nameof(RowRatings), m => m.RowRatings),
        (nameof(LikeRating), m => m.LikeRating),
    ];

    private readonly ToastCenter _toasts;
    private readonly IStrings _strings;
    private readonly Func<bool> _isSignedIn;
    private readonly Func<WatchTarget, CancellationToken, Task<WatchNext>>? _watchNext;
    private readonly bool _canRate;
    private readonly TimeProvider _timeProvider;
    private readonly TimeSpan _pendingTimeout;
    private readonly TimeSpan _doubleClickInterval;
    private readonly Dictionary<VideoId, QueueRef> _queueRefs = [];
    private readonly object?[] _published;

    private CancellationTokenSource? _detailsLoad;
    private CancellationTokenSource? _startLimit;
    private (string Key, long At)? _lastLoad;

    /// <summary>The rating the clicked row showed, until the player reports its own for that track.</summary>
    private (VideoId VideoId, Rating Rating)? _startingRating;

    /// <param name="watchNext">Loads the details of a track and the queue of a collection; <see langword="null"/> leaves both out.</param>
    /// <param name="rateVideo">Writes a rating as the channel the session acts as; <see langword="null"/> when there is no service to write to.</param>
    /// <param name="pageId">The channel the session acts as, <see langword="null"/> for the personal profile.</param>
    /// <param name="resolveQueue">The tracks of a collection; taken from <paramref name="watchNext"/> unless given.</param>
    /// <param name="pendingTimeout">How long a start may take before it is given up; 20 seconds unless given.</param>
    /// <param name="doubleClickInterval">A second click on the same row within it is not a second request.</param>
    public NowPlayingViewModel(
        IPlayerPort player,
        ToastCenter toasts,
        IStrings strings,
        IPlaybackSettings settings,
        Func<bool> isSignedIn,
        ICatalogRepository? catalog = null,
        Func<WatchTarget, CancellationToken, Task<WatchNext>>? watchNext = null,
        Func<VideoId, Rating, Task>? rateVideo = null,
        Func<string?>? pageId = null,
        Func<WatchTarget, Task<IReadOnlyList<VideoId>>>? resolveQueue = null,
        TimeSpan? pendingTimeout = null,
        TimeSpan? doubleClickInterval = null,
        TimeProvider? timeProvider = null)
    {
        Player = player;
        _toasts = toasts;
        _strings = strings;
        _isSignedIn = isSignedIn;
        _watchNext = watchNext;
        _canRate = rateVideo is not null;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _pendingTimeout = pendingTimeout ?? TimeSpan.FromSeconds(20);
        _doubleClickInterval = doubleClickInterval ?? TimeSpan.FromMilliseconds(500);

        if (resolveQueue is null && watchNext is not null)
        {
            resolveQueue = async target =>
                [.. (await watchNext(target, CancellationToken.None)).Queue.Items.Select(item => item.Song.VideoId)];
        }

        Playback = new PlaybackService(
            player, settings, catalog, resolveQueue, TimeSpan.FromSeconds(MotionTokens.ToastSeconds), timeProvider: _timeProvider)
        {
            OnNotice = Show,
            OnLoad = OnLoad,
            OnStartHeldChanged = OnStartHeldChanged,
        };
        Library = new LibraryService(isSignedIn, rateVideo ?? ((_, _) => Task.CompletedTask), pageId) { OnNotice = Show };
        Library.PropertyChanged += (_, _) => Publish();
        _published = Snapshot();
    }

    public IPlayerPort Player { get; }

    public PlaybackService Playback { get; }

    public LibraryService Library { get; }

    /// <summary>Called with the album of a track once its details are in, for the system's Now Playing.</summary>
    public Action<VideoId, string?>? AlbumChanged { get; set; }

    public SongInfo? Song => Player.Song;

    public double Elapsed => Player.Elapsed;

    public double Volume => Player.Volume;

    public bool IsMuted => Player.IsMuted;

    public RepeatMode RepeatMode => Player.RepeatMode;

    public bool IsShuffled => Player.IsShuffled;

    public bool IsAd => Player.IsAd;

    public bool IsSignedIn => _isSignedIn();

    public TrackDetails? Details { get; private set; }

    public TrackDetails? CurrentDetails => Details is { } details && details.VideoId == Song?.VideoId ? details : null;

    public bool IsLyricsUnavailable => CurrentDetails is { LyricsBrowseId: null };

    public bool DetailsFailed { get; private set; }

    public LikePrompt? LikePrompt
    {
        get;
        set => SetProperty(ref field, value);
    }

    public bool TimeShowsRemaining
    {
        get;
        set => SetProperty(ref field, value);
    }

    /// <summary>What a click asked to play, until the player reports a song or gives up, so the bar answers at once.</summary>
    public MusicItem? PendingItem { get; private set; }

    /// <summary>A start is waiting for the player; <see cref="PendingItem"/> is <see langword="null"/> when the request carried no title.</summary>
    public bool IsStarting { get; private set; }

    /// <summary>A call is holding the start back.</summary>
    public bool IsStartHeld { get; private set; }

    public bool ShowsSpinner => !IsStartHeld && (Player.IsBuffering || IsStarting);

    /// <summary><see cref="IPlayerPort.IsPaused"/> can still be the earlier track's just after a held load.</summary>
    public bool ShowsPlay => IsStartHeld || Player.IsPaused;

    public IReadOnlyDictionary<VideoId, Rating> RowRatings => Library.RowRatings;

    /// <summary>
    /// The player's own status for the playing track: the <c>next</c> overlay, else the page's once details are in or
    /// failed; <see langword="null"/> while <c>next</c> is pending.
    /// </summary>
    public Rating? PlayerRating =>
        CurrentDetails?.Rating ?? (CurrentDetails is not null || DetailsFailed ? RatingOf(Player.Like) : null);

    /// <summary>What the bar shows for the playing track: a rating made this session, then the player's status, then the clicked row's.</summary>
    public Rating LikeRating
    {
        get
        {
            if (Song?.VideoId is not { } videoId)
            {
                return RatingOf(Player.Like);
            }

            if (RowRatings.TryGetValue(videoId, out Rating made))
            {
                return made;
            }

            return PlayerRating
                ?? (_startingRating is { } starting && starting.VideoId == videoId ? starting.Rating : RatingOf(Player.Like));
        }
    }

    /// <summary>Follows the player until <paramref name="cancellationToken"/> is cancelled. Call once, before the player starts.</summary>
    public async Task RunAsync(CancellationToken cancellationToken = default)
    {
        Playback.Start();
        try
        {
            await foreach (PlaybackEvent playbackEvent in Player.Events(cancellationToken))
            {
                Playback.Handle(playbackEvent);
                Handle(playbackEvent);
                if (IsStarting && !Playback.IsStartWaiting)
                {
                    ClearPending();
                }

                Publish();
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
    }

    public void Dispose()
    {
        Cancel(ref _detailsLoad);
        Cancel(ref _startLimit);
        Playback.Dispose();
    }

    public void ResumeLastSession()
    {
        Playback.ResumeLastSession();
        Publish();
    }

    /// <summary>Saves the position as it is now, for quitting.</summary>
    public void SavePosition() => Playback.SavePosition();

    public void TogglePlay() => Perform(new PlayerCommand.TogglePlay());

    public void Previous() => Perform(new PlayerCommand.Previous());

    public void Next() => Perform(new PlayerCommand.Next());

    public void Seek(double seconds) => Perform(new PlayerCommand.Seek(seconds));

    public void Skip(double seconds) => Perform(new PlayerCommand.Skip(seconds));

    public void SetVolume(double level) => Playback.SetVolume(level);

    public void AdjustVolume(int steps) => Playback.AdjustVolume(steps);

    public void ToggleMute() => Playback.ToggleMute();

    public void CycleRepeat() => Playback.CycleRepeat();

    public void ToggleShuffle() => Playback.ToggleShuffle();

    public void ToggleLike() => Rate(Rating.Like, NowPlaying.LikePrompt.Like);

    public void ToggleDislike() => Rate(Rating.Dislike, NowPlaying.LikePrompt.Dislike);

    public void Rate(VideoId videoId, Rating rating)
    {
        if (_canRate)
        {
            Library.Rate(videoId, rating);
        }
    }

    public void RateAll(Rating rating, Func<Task<RateAllList>> list) => Library.RateAll(rating, list);

    public void RateAll(Rating rating, Func<CancellationToken, Task<RateAllList>> list) => Library.RateAll(rating, list);

    public void NoteStartingRating(Rating? rating, VideoId videoId)
    {
        _startingRating = rating is { } value ? (videoId, value) : null;
        Publish();
    }

    public void NetworkChanged(bool isOnline) => Playback.NetworkChanged(isOnline);

    /// <summary>
    /// Called when the content identity changes: ratings, a pending collection play and the track to resume belong to
    /// the old account.
    /// </summary>
    public void ResetAccountState()
    {
        ClearPending();
        Playback.ResetSession();
        Library.Reset();
        QueueInfo = null;
        _queueRefs.Clear();
        _startingRating = null;
        Publish();
    }

    public void Perform(PlayerCommand command)
    {
        switch (command)
        {
            // Explicit: a toggle would cancel the held start, or pause a page that briefly started by itself.
            case PlayerCommand.Play or PlayerCommand.TogglePlay when IsStartHeld:
                Playback.Perform(new PlayerCommand.Play());
                break;

            case PlayerCommand.Play when IsStarting:
                break;

            case PlayerCommand.Pause or PlayerCommand.TogglePlay when IsStarting:
                ClearPending();
                Playback.Perform(new PlayerCommand.Pause());
                break;

            case PlayerCommand.Play or PlayerCommand.TogglePlay when Playback.CanStartWaitingTrack:
                MarkPending(null);
                // Explicit: a toggle would turn into Pause if the page had briefly started by itself.
                Playback.Perform(new PlayerCommand.Play());
                break;

            default:
                Playback.Perform(command);
                break;
        }

        Publish();
    }

    public void Play(MusicItem item)
    {
        switch (item)
        {
            case MusicItem.TrackItem { Value: var track }:
                if (!track.IsAvailable || IsRepeatedClick(track.VideoId.RawValue + track.PlaylistId?.RawValue))
                {
                    return;
                }

                MarkPending(item);
                break;

            case MusicItem.EpisodeItem { Value: var episode }:
                if (!episode.IsAvailable || IsRepeatedClick(episode.VideoId.RawValue))
                {
                    return;
                }

                MarkPending(item);
                break;

            case MusicItem.AlbumItem or MusicItem.PlaylistItem or MusicItem.PodcastItem:
                MarkPending(item);
                break;
        }

        Playback.Play(item);
        Publish();
    }

    public void Play(WatchTarget? target)
    {
        MarkPending(null);
        Playback.Play(target);
        Publish();
    }

    public void StartRadio(Track track)
    {
        if (!track.IsAvailable || IsRepeatedClick("radio:" + track.VideoId.RawValue))
        {
            return;
        }

        MarkPending(new MusicItem.TrackItem(track));
        Playback.StartRadio(track);
        Publish();
    }

    public void StartRadio(MusicItem item)
    {
        if (item is MusicItem.TrackItem { Value: var track })
        {
            StartRadio(track);
            return;
        }

        if (item is MusicItem.AlbumItem or MusicItem.PlaylistItem or MusicItem.ArtistItem)
        {
            MarkPending(item);
        }

        Playback.StartRadio(item);
        Publish();
    }

    public void Shuffle(MusicItem item)
    {
        if (item is MusicItem.AlbumItem or MusicItem.PlaylistItem or MusicItem.ArtistItem)
        {
            MarkPending(item);
        }

        Playback.Shuffle(item);
        Publish();
    }

    public bool IsPending(MusicItem item) => !IsStartHeld && PendingItem == item;

    public bool IsPlaying(MusicItem item)
    {
        if (Song is not { } current)
        {
            return false;
        }

        return item switch
        {
            MusicItem.TrackItem { Value: var track } => current.VideoId == track.VideoId,
            MusicItem.AlbumItem { Value: var album } => Matches(current.PlaylistId, album.PlayTarget),
            MusicItem.PlaylistItem { Value: var playlist } => Matches(
                current.PlaylistId, playlist.PlayTarget ?? PlaybackService.TargetOfPlaylist(playlist.BrowseId)),
            MusicItem.EpisodeItem { Value: var episode } => current.VideoId == episode.VideoId,
            _ => false,
        };
    }

    /// <summary>What a row shows: a rating made this session, then the player's for the playing track, then the page's.</summary>
    public Rating? RatingOf(Track track)
    {
        ArgumentNullException.ThrowIfNull(track);
        return RowRatings.TryGetValue(track.VideoId, out Rating made) ? made
            : (Song?.VideoId == track.VideoId ? PlayerRating : null) ?? track.Rating;
    }

    public void ReloadDetails()
    {
        if (Song is { } song)
        {
            StartDetailsLoad(song);
        }
    }

    /// <summary>Loaded here rather than from a view, so Now Playing gets the album with every window closed.</summary>
    internal async Task LoadDetailsAsync(SongInfo song, CancellationToken cancellationToken = default)
    {
        Details = null;
        DetailsFailed = false;
        QueueInfo = null;
        Publish();
        if (_watchNext is null)
        {
            return;
        }

        WatchNext next;
        try
        {
            next = await _watchNext(new WatchTarget(song.VideoId, song.PlaylistId), cancellationToken);
        }
        catch (Exception)
        {
            if (!cancellationToken.IsCancellationRequested && Song?.VideoId == song.VideoId)
            {
                DetailsFailed = true;
                Publish();
            }

            return;
        }

        if (cancellationToken.IsCancellationRequested || Song?.VideoId != song.VideoId)
        {
            return;
        }

        // An episode is dropped from Up next, so a video missing from the queue has no details rather than failed.
        Track? item = next.Queue.Items.FirstOrDefault(entry => entry.Song.VideoId == song.VideoId)?.Song;
        Details = new TrackDetails(
            song.VideoId,
            item?.Artists ?? [],
            item?.Album,
            item?.IsVideo ?? false,
            next.LyricsBrowseId,
            next.RelatedBrowseId,
            next.RatedVideoId == song.VideoId ? next.Rating : null);
        AlbumChanged?.Invoke(song.VideoId, item?.Album?.Name);
        QueueInfo = new QueueInfo(
            next.PlayingFrom,
            next.PlaylistId,
            [.. next.Chips
                .Where(chip => chip.WatchTarget is not null)
                .Select(chip => new QueueChip(chip.Title, chip.WatchTarget!, chip.IsSelected))]);
        foreach (QueueItem entry in next.Queue.Items)
        {
            _queueRefs[entry.Song.VideoId] = new QueueRef(entry.Song.Artists, entry.Song.Album);
        }

        Publish();
        // The artists and albums of the queue rows came with this answer, though the queue itself did not change.
        OnPropertyChanged(nameof(QueueSongs));
    }

    private void StartDetailsLoad(SongInfo song)
    {
        Cancel(ref _detailsLoad);
        _detailsLoad = new CancellationTokenSource();
        _ = LoadDetailsAsync(song, _detailsLoad.Token);
    }

    private void Handle(PlaybackEvent playbackEvent)
    {
        switch (playbackEvent)
        {
            case PlaybackEvent.SongChanged { Song: var song }:
                StartDetailsLoad(song);
                break;

            case PlaybackEvent.Stopped:
                Cancel(ref _detailsLoad);
                Details = null;
                DetailsFailed = false;
                _startingRating = null;
                break;

            case PlaybackEvent.AdChanged { IsAd: false } when IsStarting && !IsStartHeld:
                StartLimit();
                break;

            case PlaybackEvent.Error { PlayerError: PlayerError.Unavailable }:
                _toasts.Show(_strings.GetString(StringKeys.ThisTrackIsUnavailable));
                break;
        }
    }

    private void Rate(Rating target, LikePrompt prompt)
    {
        if (!IsSignedIn)
        {
            LikePrompt = prompt;
            return;
        }

        if (Song?.VideoId is { } videoId)
        {
            Library.Rate(videoId, LikeRating == target ? Rating.Indifferent : target);
        }
    }

    /// <summary>A row is a plain button, so a double-click would send the same request twice.</summary>
    private bool IsRepeatedClick(string key)
    {
        long instant = _timeProvider.GetTimestamp();
        if (_lastLoad is { } last && last.Key == key && _timeProvider.GetElapsedTime(last.At, instant) < _doubleClickInterval)
        {
            return true;
        }

        _lastLoad = (key, instant);
        return false;
    }

    private void OnLoad()
    {
        if (IsStarting && !IsStartHeld)
        {
            StartLimit();
        }
    }

    private void OnStartHeldChanged(bool held)
    {
        if (held == IsStartHeld)
        {
            return;
        }

        IsStartHeld = held;
        if (held)
        {
            Cancel(ref _startLimit);
        }
        else if (!Playback.IsStartWaiting)
        {
            ClearPending();
        }
        else if (IsStarting)
        {
            StartLimit();
        }

        Publish();
    }

    private void MarkPending(MusicItem? item)
    {
        PendingItem = item;
        IsStarting = true;
        StartLimit();
    }

    private void ClearPending()
    {
        Cancel(ref _startLimit);
        PendingItem = null;
        IsStarting = false;
    }

    private void StartLimit()
    {
        Cancel(ref _startLimit);
        _startLimit = new CancellationTokenSource();
        _ = GiveUpAfterLimitAsync(_startLimit.Token);
    }

    private async Task GiveUpAfterLimitAsync(CancellationToken cancellationToken)
    {
        // An ad reports no song, so time spent on one is not a failed start.
        do
        {
            await Task.Delay(_pendingTimeout, _timeProvider, cancellationToken).ConfigureAwait(
                ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }
        }
        while (IsAd);

        ClearPending();
        bool failed = Playback.StartTimedOut();
        Publish();
        if (failed)
        {
            _toasts.Show(_strings.GetString(StringKeys.PlaybackDidntStartTryAgain));
        }
    }

    private object?[] Snapshot() => [.. Observed.Select(property => property.Read(this))];

    private void Publish()
    {
        object?[] current = Snapshot();
        List<string> changed = [];
        for (int i = 0; i < current.Length; i++)
        {
            if (!Equals(_published[i], current[i]))
            {
                _published[i] = current[i];
                changed.Add(Observed[i].Name);
            }
        }

        foreach (string name in changed)
        {
            OnPropertyChanged(name);
        }
    }

    private static void Cancel(ref CancellationTokenSource? source)
    {
        source?.Cancel();
        source?.Dispose();
        source = null;
    }

    private static bool Matches(PlaylistId? playlistId, WatchTarget? target) =>
        playlistId is { } playing && target?.PlaylistId is { } wanted && playing == wanted;

    private static Rating RatingOf(LikeStatus status) => status switch
    {
        LikeStatus.Like => Rating.Like,
        LikeStatus.Dislike => Rating.Dislike,
        _ => Rating.Indifferent,
    };
}
