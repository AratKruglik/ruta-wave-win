using RutaWave.Music.Catalog;
using RutaWave.Music.Playback;
using RutaWave.Music.SharedKernel;
using RutaWave.Music.Tests.Library;
using Xunit;

namespace RutaWave.Music.Tests.Playback;

public sealed class PlaybackServiceTests : IDisposable
{
    private readonly SingleThreadedContext _context = SingleThreadedContext.Install();

    public void Dispose() => _context.Dispose();

    private sealed class FakePlayer : IPlayerPort
    {
        public SongInfo? Song { get; set; }
        public double Elapsed { get; set; }
        public bool IsPaused { get; set; } = true;
        public bool IsReady { get; set; } = true;
        public bool IsBuffering { get; set; }
        public bool IsAd { get; set; }
        public double Volume { get; set; } = 0.5;
        public bool IsMuted { get; set; }
        public LikeStatus Like { get; set; } = LikeStatus.Indifferent;
        public RepeatMode RepeatMode { get; set; } = RepeatMode.Off;
        public bool IsShuffled { get; set; }
        public IReadOnlyList<QueueEntry> Queue { get; set; } = [];
        public List<PlayerCommand> Sent { get; } = [];

        public void Send(PlayerCommand command) => Sent.Add(command);

        public async IAsyncEnumerable<PlaybackEvent> Events([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.CompletedTask;
            yield break;
        }
    }

    private sealed class FakeSettings : IPlaybackSettings
    {
        public double Volume { get; set; } = 0.7;
        public bool IsMuted { get; set; }
        public RepeatMode PlaybackRepeat { get; set; } = RepeatMode.Off;
        public bool Shuffle { get; set; }
        public bool ResumeOnStart { get; set; } = true;
        public bool PauseDuringCalls { get; set; } = true;
        public bool ResumeAfterCall { get; set; } = true;
        public LastPlayback? LastPlayback { get; set; }
    }

    private sealed class FakeCatalog(PodcastPage podcastPage, WatchTarget? albumShuffle = null) : ICatalogRepository
    {
        public Task<BrowsePage> HomeAsync(string? paramsValue = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<BrowsePage> BrowseAsync(BrowseTarget target, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<Page<Shelf>> BrowseContinuationAsync(string token, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<AlbumPage> AlbumAsync(BrowseTarget target, CancellationToken cancellationToken = default) =>
            albumShuffle is null
                ? throw new NotSupportedException()
                : Task.FromResult(new AlbumPage(
                    new PageHeader("A", Shuffle: albumShuffle),
                    Type: null,
                    Year: null,
                    AudioPlaylistId: null,
                    Tracks: default,
                    Shelves: default));
        public Task<ArtistPage> ArtistAsync(BrowseTarget target, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<PlaylistPage> PlaylistAsync(BrowseTarget target, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<Page<Track>> PlaylistContinuationAsync(string token, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<PodcastPage> PodcastAsync(BrowseTarget target, CancellationToken cancellationToken = default) => Task.FromResult(podcastPage);
        public Task<Page<Episode>> PodcastContinuationAsync(string token, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<ChartsPage> ChartsAsync(string? country = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<SearchResults> SearchAsync(string query, string? paramsValue = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<Page<MusicItem>> SearchContinuationAsync(string token, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<SearchSuggestions> SearchSuggestionsAsync(string input, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class Rejected(RemoteFailure failure) : Exception, IClassifiedFailure
    {
        public RemoteFailure RemoteFailure { get; } = failure;
    }

    private static SongInfo Song(string id, string? playlist = null) =>
        new(
            VideoId.Create(id),
            "T",
            "A",
            200,
            new Uri("https://music.youtube.com"),
            PlaylistId: playlist is null ? null : PlaylistId.Create(playlist));

    private static QueueEntry Entry(string id, bool current = false) =>
        new(VideoId.Create(id), "T", "A", null, 1, current);

    private static PodcastPage Show(IReadOnlyList<Episode> episodes) =>
        new(new PageHeader("Show"), PlaylistId: null, new Page<Episode>(new EquatableList<Episode>([.. episodes]), Continuation: null));

    private Task WaitUntilAsync(Func<bool> condition)
    {
        _context.WaitUntil(condition);
        return Task.CompletedTask;
    }

    private readonly FakePlayer _player = new();
    private readonly FakeSettings _settings = new();
    private readonly ManualTimeProvider _clock = new();

    private PlaybackService Service(
        Func<WatchTarget, Task<IReadOnlyList<VideoId>>>? upNext = null,
        TimeSpan? silentStartLimit = null) =>
        new(_player, _settings, catalog: null, upNext, silentStartLimit: silentStartLimit, timeProvider: _clock);

    [Fact]
    public void AFetchBegunOverALoadingTrackPausesItAndATimeoutThenLeavesPlaybackAlone()
    {
        _settings.LastPlayback = new LastPlayback(VideoId.Create("abc"), null, 42);
        _player.IsReady = false;
        TaskCompletionSource<IReadOnlyList<VideoId>> never = new();
        using PlaybackService playback = Service(_ => never.Task);
        playback.ResumeLastSession();
        playback.Play(new WatchTarget(PlaylistId: PlaylistId.Create("RD1")));
        Assert.Equal(new PlayerCommand.Pause(), _player.Sent[^1]);
        PlayerCommand[] sent = [.. _player.Sent];
        playback.StartTimedOut();
        Assert.Equal(sent, _player.Sent);
    }

    [Fact]
    public void AnIdentityChangeDropsTheWaitingPick()
    {
        _player.IsReady = false;
        using PlaybackService playback = Service();
        playback.Perform(new PlayerCommand.Load(VideoId.Create("abc"), null));
        playback.ResetSession();
        playback.ResumeLastSession();
        Assert.Empty(_player.Sent);
        Assert.False(playback.IsStartWaiting);
    }

    [Fact]
    public void TheWaitingPickKeepsTheHoldOfACallThatBeganAfterIt()
    {
        _player.IsReady = false;
        using PlaybackService playback = Service();
        playback.Perform(new PlayerCommand.Load(VideoId.Create("abc"), null));
        playback.CallChanged(isInCall: true);
        playback.ResumeLastSession();
        playback.Handle(new PlaybackEvent.PlaybackChanged(IsPaused: false, Elapsed: 0));
        Assert.Equal(
            [new PlayerCommand.Load(VideoId.Create("abc"), null), new PlayerCommand.Pause(), new PlayerCommand.Pause()],
            _player.Sent);
    }

    public static TheoryData<PlayerCommand> QueueMoves =>
    [
        new PlayerCommand.Next(),
        new PlayerCommand.Previous(),
        new PlayerCommand.PlayQueueItem(1),
    ];

    [Theory]
    [MemberData(nameof(QueueMoves))]
    public void QueueMovesBeforeThePlayerIsReadyAreDropped(PlayerCommand command)
    {
        _player.IsReady = false;
        using PlaybackService playback = Service();
        playback.Perform(new PlayerCommand.Load(VideoId.Create("abc"), null));
        playback.Perform(command);
        playback.ResumeLastSession();
        Assert.Equal([new PlayerCommand.Load(VideoId.Create("abc"), null)], _player.Sent);
    }

    [Fact]
    public void ALoadStopsWaitingOnlyForItsOwnPlayingReportOrAnUnavailableTrack()
    {
        using PlaybackService playback = Service();
        playback.ResumeLastSession();
        _player.Song = Song("old");
        playback.Perform(new PlayerCommand.Load(VideoId.Create("abc"), null));
        playback.Handle(new PlaybackEvent.PlaybackChanged(IsPaused: false, Elapsed: 1));
        Assert.True(playback.IsStartWaiting);
        playback.Handle(new PlaybackEvent.Error(new PlayerError.Unavailable(VideoId.Create("abc"))));
        Assert.False(playback.IsStartWaiting);
    }

    [Fact]
    public void PlayOffersNothingToStartWhenRestoringIsSwitchedOff()
    {
        _settings.LastPlayback = new LastPlayback(VideoId.Create("abc"), null, 42);
        _settings.ResumeOnStart = false;
        _player.IsReady = false;
        using PlaybackService playback = Service();
        Assert.False(playback.CanStartWaitingTrack);
    }

    [Fact]
    public void APodcastWithNoCatalogLeavesNothingWaiting()
    {
        using PlaybackService playback = Service();
        playback.Play(new MusicItem.PodcastItem(new Podcast("MPSP1", "Show")));
        Assert.False(playback.IsStartWaiting);
    }

    [Fact]
    public void PausingWhileOfflineCancelsTheReconnectRecovery()
    {
        using PlaybackService playback = Service();
        _player.Song = Song("abc");
        _player.IsPaused = false;
        playback.NetworkChanged(isOnline: false);
        playback.Perform(new PlayerCommand.Pause());
        playback.NetworkChanged(isOnline: true);
        Assert.Equal([new PlayerCommand.Pause()], _player.Sent);
    }

    [Fact]
    public void AfterATimeoutTheNextFetchDoesNotPauseTheResumedTrack()
    {
        TaskCompletionSource<IReadOnlyList<VideoId>> never = new();
        using PlaybackService playback = Service(_ => never.Task);
        _player.Song = Song("y");
        playback.Perform(new PlayerCommand.Load(VideoId.Create("x"), null));
        playback.StartTimedOut();
        playback.Perform(new PlayerCommand.Play());
        playback.Handle(new PlaybackEvent.PlaybackChanged(IsPaused: false, Elapsed: 1));
        PlayerCommand[] sent = [.. _player.Sent];
        playback.Play(new WatchTarget(PlaylistId: PlaylistId.Create("RD1")));
        Assert.Equal(sent, _player.Sent);
    }

    [Fact]
    public async Task ATimeoutAfterALateFetchPausesTheLoadItLedTo()
    {
        using PlaybackService playback = Service(_ => Task.FromResult<IReadOnlyList<VideoId>>([VideoId.Create("abc")]));
        playback.Play(new WatchTarget(PlaylistId: PlaylistId.Create("RD1")));
        await WaitUntilAsync(() => _player.Sent.Count > 0);
        playback.StartTimedOut();
        Assert.Equal(
            [new PlayerCommand.Load(VideoId.Create("abc"), PlaylistId.Create("RD1")), new PlayerCommand.Pause()],
            _player.Sent);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ACancelledOrTimedOutStartThatIsUnavailableSkipsNothing(bool timedOut)
    {
        using PlaybackService playback = Service();
        playback.ResumeLastSession();
        _player.Queue = [Entry("a", current: true), Entry("b")];
        playback.Perform(new PlayerCommand.Load(VideoId.Create("x"), null));
        if (timedOut)
        {
            playback.StartTimedOut();
        }
        else
        {
            playback.Perform(new PlayerCommand.Pause());
        }

        playback.Handle(new PlaybackEvent.Error(new PlayerError.Unavailable(VideoId.Create("x"))));
        _clock.Advance(PlaybackRules.UnavailableSkipDelay + TimeSpan.FromMilliseconds(300));
        Assert.DoesNotContain(new PlayerCommand.Next(), _player.Sent);
    }

    [Fact]
    public void ARestoredTrackResumedByToggleSkipsAgainWhenUnavailable()
    {
        _settings.LastPlayback = new LastPlayback(VideoId.Create("a"), null, 0);
        _player.IsReady = false;
        using PlaybackService playback = Service();
        playback.ResumeLastSession();
        _player.IsReady = true;
        _player.IsPaused = true;
        _player.Queue = [Entry("a", current: true), Entry("b")];
        playback.Handle(new PlaybackEvent.SongChanged(Song("a")));
        playback.Perform(new PlayerCommand.TogglePlay());
        playback.Handle(new PlaybackEvent.Error(new PlayerError.Unavailable(VideoId.Create("a"))));
        _clock.Advance(PlaybackRules.UnavailableSkipDelay + TimeSpan.FromMilliseconds(300));
        Assert.Equal(new PlayerCommand.Next(), _player.Sent[^1]);
    }

    [Fact]
    public void ATimeoutDuringACallKeepsTheCallHold()
    {
        using PlaybackService playback = Service();
        playback.ResumeLastSession();
        playback.Perform(new PlayerCommand.Load(VideoId.Create("x"), null));
        playback.CallChanged(isInCall: true);
        playback.StartTimedOut();
        PlayerCommand[] sent = [.. _player.Sent];
        playback.Handle(new PlaybackEvent.PlaybackChanged(IsPaused: false, Elapsed: 0));
        Assert.Equal([.. sent, new PlayerCommand.Pause()], _player.Sent);
    }

    [Fact]
    public void StartRestoresTheSavedVolume()
    {
        using PlaybackService playback = Service();
        playback.Start();
        Assert.Equal([new PlayerCommand.SetVolume(0.7)], _player.Sent);
    }

    [Fact]
    public void ResumeBringsBackTheLastTrackOnce()
    {
        _settings.LastPlayback = new LastPlayback(VideoId.Create("abc"), PlaylistId.Create("PL1"), 42);
        using PlaybackService playback = Service();
        playback.ResumeLastSession();
        playback.ResumeLastSession();
        Assert.Equal([new PlayerCommand.Resume(VideoId.Create("abc"), PlaylistId.Create("PL1"), 42)], _player.Sent);
    }

    [Fact]
    public void PositionsAreNotSavedUntilTheResumedTrackReachesItsPosition()
    {
        _settings.LastPlayback = new LastPlayback(VideoId.Create("abc"), null, 42);
        using PlaybackService playback = Service();
        playback.ResumeLastSession();
        _player.Song = Song("abc");
        playback.Handle(new PlaybackEvent.SongChanged(Song("abc")));
        playback.Handle(new PlaybackEvent.PlaybackChanged(IsPaused: true, Elapsed: 0));
        Assert.Equal(42, _settings.LastPlayback?.Elapsed);
        playback.Handle(new PlaybackEvent.TimeChanged(43));
        playback.Handle(new PlaybackEvent.PlaybackChanged(IsPaused: true, Elapsed: 43));
        Assert.Equal(43, _settings.LastPlayback?.Elapsed);
    }

    [Fact]
    public void TimeTicksSaveOnlyEveryFewSeconds()
    {
        using PlaybackService playback = Service();
        _player.Song = Song("abc");
        playback.Handle(new PlaybackEvent.SongChanged(Song("abc")));
        playback.Handle(new PlaybackEvent.TimeChanged(2));
        Assert.Equal(0, _settings.LastPlayback?.Elapsed);
        playback.Handle(new PlaybackEvent.TimeChanged(PlaybackRules.PositionSaveInterval));
        Assert.Equal(PlaybackRules.PositionSaveInterval, _settings.LastPlayback?.Elapsed);
    }

    [Fact]
    public void AReadyPlayerIsBroughtToTheSavedRepeatAndShuffle()
    {
        _settings.PlaybackRepeat = RepeatMode.One;
        _settings.Shuffle = true;
        using PlaybackService playback = Service();
        playback.Handle(new PlaybackEvent.Ready());
        playback.Handle(new PlaybackEvent.RepeatChanged(RepeatMode.Off));
        playback.Handle(new PlaybackEvent.ShuffleChanged(false));
        playback.Handle(new PlaybackEvent.RepeatChanged(RepeatMode.Off));
        Assert.Equal(
            [new PlayerCommand.CycleRepeat(), new PlayerCommand.CycleRepeat(), new PlayerCommand.ToggleShuffle()],
            _player.Sent);
    }

    [Fact]
    public void UserChangesAreSavedOnlyWhileThePlayerIsReady()
    {
        using PlaybackService playback = Service();
        playback.CycleRepeat();
        Assert.Equal(RepeatMode.All, _settings.PlaybackRepeat);
        _player.IsReady = false;
        playback.ToggleShuffle();
        Assert.False(_settings.Shuffle);
        Assert.Equal([new PlayerCommand.CycleRepeat(), new PlayerCommand.ToggleShuffle()], _player.Sent);
    }

    [Fact]
    public async Task APlaylistOnlyTargetLoadsItsFirstTrack()
    {
        using PlaybackService playback = Service(_ => Task.FromResult<IReadOnlyList<VideoId>>([VideoId.Create("first"), VideoId.Create("second")]));
        playback.Play(new WatchTarget(PlaylistId: PlaylistId.Create("PL1")));
        await WaitUntilAsync(() => _player.Sent.Count > 0);
        Assert.Equal([new PlayerCommand.Load(VideoId.Create("first"), PlaylistId.Create("PL1"))], _player.Sent);
    }

    [Fact]
    public async Task ATargetWithNothingToPlayReportsIt()
    {
        int cannotPlay = 0;
        using PlaybackService playback = Service(_ => Task.FromResult<IReadOnlyList<VideoId>>([]));
        playback.OnNotice = notice => { if (notice is PlaybackNotice.CannotPlay) cannotPlay++; };
        playback.Play((WatchTarget?)null);
        playback.Play(new WatchTarget(PlaylistId: PlaylistId.Create("PL1")));
        await WaitUntilAsync(() => cannotPlay == 2);
        Assert.Equal(2, cannotPlay);
        Assert.Empty(_player.Sent);
    }

    [Fact]
    public void RadioForATrackWithoutAPlaylistUsesTheTrackRadio()
    {
        using PlaybackService playback = Service();
        playback.StartRadio(new Track(VideoId.Create("abc"), "T"));
        Assert.Equal([new PlayerCommand.Load(VideoId.Create("abc"), PlaylistId.Create("RDAMVMabc"))], _player.Sent);
    }

    [Theory]
    [InlineData("LM")]
    [InlineData("RDEM1")]
    public void RadioIsSeededFromTheTrackNotTheListItSitsIn(string list)
    {
        using PlaybackService playback = Service();
        playback.StartRadio(new Track(VideoId.Create("abc"), "T", PlaylistId: PlaylistId.Create(list)));
        Assert.Equal([new PlayerCommand.Load(VideoId.Create("abc"), PlaylistId.Create("RDAMVMabc"))], _player.Sent);
    }

    [Fact]
    public void ATrackWithoutAPlaylistPlaysItsOwnMix()
    {
        using PlaybackService playback = Service();
        playback.Play(new Track(VideoId.Create("abc"), "T"));
        Assert.Equal([new PlayerCommand.Load(VideoId.Create("abc"), PlaylistId.Create("RDAMVMabc"))], _player.Sent);
    }

    [Fact]
    public void ATrackKeepsThePlaylistItSitsIn()
    {
        using PlaybackService playback = Service();
        playback.Play(new Track(VideoId.Create("abc"), "T", PlaylistId: PlaylistId.Create("PL1")));
        Assert.Equal([new PlayerCommand.Load(VideoId.Create("abc"), PlaylistId.Create("PL1"))], _player.Sent);
    }

    [Fact]
    public void AnUnavailableTrackIsNotPlayed()
    {
        using PlaybackService playback = Service();
        playback.Play(new Track(VideoId.Create("abc"), "T", IsAvailable: false));
        Assert.Empty(_player.Sent);
    }

    [Fact]
    public void ResetForgetsTheTrackToResume()
    {
        _settings.LastPlayback = new LastPlayback(VideoId.Create("abc"), null, 1);
        using PlaybackService playback = Service();
        playback.ResetSession();
        playback.ResumeLastSession();
        Assert.Null(_settings.LastPlayback);
        Assert.Empty(_player.Sent);
    }

    [Fact]
    public void AnEnqueueIsAnnouncedOnlyOnceThePlayerConfirmsIt()
    {
        List<string> notices = [];
        using PlaybackService playback = Service();
        playback.OnNotice = notice =>
        {
            if (notice is PlaybackNotice.Enqueued enqueued)
            {
                notices.Add(enqueued.PlayNext ? "next" : "end");
            }
        };
        _player.Queue = [Entry("a", current: true)];
        playback.Enqueue([VideoId.Create("b")], playNext: true);
        Assert.Equal([new PlayerCommand.Enqueue(new EquatableList<VideoId>([VideoId.Create("b")]), true)], _player.Sent);
        Assert.Empty(notices);
        playback.Handle(new PlaybackEvent.QueueChanged(new EquatableList<QueueEntry>([.. _player.Queue])));
        Assert.Empty(notices);
        QueueEntry[] grown = [.. _player.Queue, Entry("b")];
        playback.Handle(new PlaybackEvent.QueueChanged(new EquatableList<QueueEntry>(grown)));
        Assert.Equal(["next"], notices);
    }

    [Fact]
    public void AnAccountSwitchDropsAPendingConfirmation()
    {
        int notices = 0;
        using PlaybackService playback = Service();
        playback.OnNotice = _ => notices++;
        _player.Queue = [Entry("a", current: true)];
        playback.Enqueue([VideoId.Create("b")], playNext: false);
        playback.ResetSession();
        playback.Handle(new PlaybackEvent.QueueChanged(new EquatableList<QueueEntry>([.. _player.Queue, Entry("b")])));
        Assert.Equal(0, notices);
    }

    [Fact]
    public void UndoOfARemovalPutsTheTrackBackWhereItWas()
    {
        UndoStep? undo = null;
        using PlaybackService playback = Service();
        playback.OnNotice = notice => { if (notice is PlaybackNotice.RemovedOne removed) undo = removed.Undo; };
        QueueEntry a = Entry("a", current: true);
        QueueEntry b = Entry("b");
        QueueEntry c = Entry("c");
        _player.Queue = [a, b, c];
        playback.RemoveQueueItem(1);
        _player.Queue = [a, c];
        playback.Handle(new PlaybackEvent.QueueChanged(new EquatableList<QueueEntry>([a, c])));
        UndoStep? redo = undo?.Run();
        playback.Handle(new PlaybackEvent.QueueChanged(new EquatableList<QueueEntry>([a, c, b])));
        Assert.Equal(
            [
                new PlayerCommand.RemoveQueueItem(1),
                new PlayerCommand.Enqueue(new EquatableList<VideoId>([VideoId.Create("b")]), false),
                new PlayerCommand.MoveQueueItem(2, 1),
            ],
            _player.Sent);
        _player.Queue = [a, b, c];
        Assert.NotNull(redo?.Run());
        Assert.Equal(new PlayerCommand.RemoveQueueItem(1), _player.Sent[^1]);
    }

    [Fact]
    public void AMoveCanBeUndoneAndRedoneButNotOnAChangedRow()
    {
        UndoStep? undo = null;
        using PlaybackService playback = Service();
        playback.OnNotice = notice => { if (notice is PlaybackNotice.Moved moved) undo = moved.Undo; };
        QueueEntry[] rows = [Entry("a", current: true), Entry("b"), Entry("c")];
        _player.Queue = rows;
        playback.MoveQueueItem(1, 2);
        QueueEntry[] moved = [rows[0], rows[2], rows[1]];
        _player.Queue = moved;
        playback.Handle(new PlaybackEvent.QueueChanged(new EquatableList<QueueEntry>(moved)));
        UndoStep? redo = undo?.Run();
        Assert.Equal(new PlayerCommand.MoveQueueItem(2, 1), _player.Sent[^1]);
        _player.Queue = rows;
        Assert.NotNull(redo?.Run());
        Assert.Equal(new PlayerCommand.MoveQueueItem(1, 2), _player.Sent[^1]);
        _player.Queue = moved;
        Assert.Null(redo?.Run());
    }

    [Fact]
    public void AnEpisodePlaysWithoutAPlaylist()
    {
        using PlaybackService playback = Service();
        playback.Play(new MusicItem.EpisodeItem(new Episode(VideoId.Create("ep1"), "E")));
        playback.Play(new Episode(VideoId.Create("ep2"), "E", IsAvailable: false));
        Assert.Equal([new PlayerCommand.Load(VideoId.Create("ep1"), null)], _player.Sent);
    }

    [Fact]
    public async Task AShowCardLoadsTheFirstAvailableEpisodeOfItsPage()
    {
        PodcastPage page = Show([new Episode(VideoId.Create("gone"), "G", IsAvailable: false), new Episode(VideoId.Create("ep1"), "E")]);
        using PlaybackService playback = new(_player, _settings, new FakeCatalog(page), upNext: null, timeProvider: _clock);
        playback.Play(new MusicItem.PodcastItem(new Podcast("MPSPPL1", "Show")));
        await WaitUntilAsync(() => _player.Sent.Count > 0);
        Assert.Equal([new PlayerCommand.Load(VideoId.Create("ep1"), null)], _player.Sent);
    }

    [Fact]
    public async Task AShowWithoutEpisodesCannotPlay()
    {
        int cannotPlay = 0;
        using PlaybackService playback = new(_player, _settings, new FakeCatalog(Show([])), upNext: null, timeProvider: _clock);
        playback.OnNotice = notice => { if (notice is PlaybackNotice.CannotPlay) cannotPlay++; };
        playback.Play(new MusicItem.PodcastItem(new Podcast("MPSPPL1", "Show")));
        await WaitUntilAsync(() => cannotPlay == 1);
        Assert.Equal(1, cannotPlay);
        Assert.Empty(_player.Sent);
    }

    [Fact]
    public void SpokenContentHasNoRadioShuffleOrQueueing()
    {
        FakeCatalog catalog = new(Show([new Episode(VideoId.Create("ep1"), "E")]));
        using PlaybackService playback = new(_player, _settings, catalog, _ => Task.FromResult<IReadOnlyList<VideoId>>([VideoId.Create("x")]), timeProvider: _clock);
        MusicItem[] items =
        [
            new MusicItem.EpisodeItem(new Episode(VideoId.Create("ep1"), "E")),
            new MusicItem.PodcastItem(new Podcast("MPSPPL1", "Show")),
        ];
        foreach (MusicItem item in items)
        {
            playback.StartRadio(item);
            playback.Shuffle(item);
            playback.Enqueue(item, playNext: true);
        }

        _context.Drain();
        Assert.Empty(_player.Sent);
    }

    // Calls

    private void Playing(string id = "abc")
    {
        _player.Song = Song(id);
        _player.IsPaused = false;
    }

    private void PausedByCall(PlaybackService playback)
    {
        Playing();
        playback.CallChanged(isInCall: true);
        _player.IsPaused = true;
    }

    [Fact]
    public async Task AShuffleThatResolvesStraightToATrackKeepsTheCallsHold()
    {
        FakeCatalog catalog = new(Show([]), albumShuffle: new WatchTarget(VideoId: VideoId.Create("abc")));
        using PlaybackService playback = new(_player, _settings, catalog, upNext: null, timeProvider: _clock);
        playback.Shuffle(new MusicItem.AlbumItem(new Album("MPREb1", "A")));
        playback.CallChanged(isInCall: true);
        _context.WaitUntil(() => _player.Sent.Count >= 3);
        await Task.CompletedTask;

        Assert.Equal(
            [new PlayerCommand.Pause(), new PlayerCommand.Load(VideoId.Create("abc"), null), new PlayerCommand.Pause()],
            _player.Sent);
        Assert.True(playback.IsStartHeld);
    }

    [Fact]
    public void ASkipScheduledBeforeACallDoesNotStartMusicInIt()
    {
        _player.Queue = [Entry("a", current: true), Entry("b")];
        using PlaybackService playback = Service();
        playback.Handle(new PlaybackEvent.Error(new PlayerError.Unavailable(VideoId.Create("a"))));
        playback.CallChanged(isInCall: true);
        _clock.Advance(PlaybackRules.UnavailableSkipDelay + TimeSpan.FromMilliseconds(300));
        Assert.DoesNotContain(new PlayerCommand.Next(), _player.Sent);
    }

    /// <summary>Fires due timers as the pool would, so their callbacks are posted to the UI context rather than run inline.</summary>
    private void AdvanceOffTheUiContext(TimeSpan delta)
    {
        SynchronizationContext.SetSynchronizationContext(null);
        try
        {
            _clock.Advance(delta);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(_context);
        }
    }

    [Fact]
    public void ASkipCancelledAfterItsTimerFiredSkipsNothing()
    {
        _player.Queue = [Entry("a", current: true), Entry("b")];
        using PlaybackService playback = Service();
        playback.Handle(new PlaybackEvent.Error(new PlayerError.Unavailable(VideoId.Create("a"))));
        AdvanceOffTheUiContext(PlaybackRules.UnavailableSkipDelay + TimeSpan.FromMilliseconds(300));
        playback.Perform(new PlayerCommand.Load(VideoId.Create("b"), null));
        _context.Drain();
        Assert.Equal([new PlayerCommand.Load(VideoId.Create("b"), null)], _player.Sent);
    }

    [Fact]
    public void AnExpiredConfirmationLeavesTheWindowOfANewerEditRunning()
    {
        int notices = 0;
        using PlaybackService playback = Service();
        playback.OnNotice = _ => notices++;
        _player.Queue = [Entry("a", current: true)];
        playback.Enqueue([VideoId.Create("b")], playNext: false);
        AdvanceOffTheUiContext(TimeSpan.FromSeconds(4));
        playback.Enqueue([VideoId.Create("c")], playNext: false);
        _context.Drain();
        _clock.Advance(TimeSpan.FromSeconds(4));
        playback.Handle(new PlaybackEvent.QueueChanged(new EquatableList<QueueEntry>([.. _player.Queue, Entry("c")])));
        Assert.Equal(0, notices);
    }

    [Fact]
    public void AHeldPickFoundUnavailableAfterTheCallDoesNotSkipOn()
    {
        _settings.ResumeAfterCall = false;
        _player.Queue = [Entry("a", current: true), Entry("b")];
        using PlaybackService playback = Service();
        playback.Perform(new PlayerCommand.Load(VideoId.Create("a"), null));
        playback.CallChanged(isInCall: true);
        playback.CallChanged(isInCall: false);
        playback.Handle(new PlaybackEvent.Error(new PlayerError.Unavailable(VideoId.Create("a"))));
        _clock.Advance(PlaybackRules.UnavailableSkipDelay + TimeSpan.FromMilliseconds(300));
        Assert.DoesNotContain(new PlayerCommand.Next(), _player.Sent);
        Assert.False(playback.IsStartHeld);
    }

    [Fact]
    public void AnOlderLoadFoundUnavailableKeepsAHeldFetchHeld()
    {
        TaskCompletionSource<IReadOnlyList<VideoId>> never = new();
        using PlaybackService playback = Service(_ => never.Task);
        playback.Perform(new PlayerCommand.Load(VideoId.Create("old"), null));
        playback.Play(new WatchTarget(PlaylistId: PlaylistId.Create("PL1")));
        playback.CallChanged(isInCall: true);
        playback.Handle(new PlaybackEvent.Error(new PlayerError.Unavailable(VideoId.Create("old"))));
        Assert.True(playback.IsStartHeld);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheCallWatchRunsWhileAStartIsWaiting(bool isFetching)
    {
        TaskCompletionSource<IReadOnlyList<VideoId>> never = new();
        using PlaybackService playback = Service(_ => never.Task);
        bool needed = false;
        playback.OnCallWatchChanged = value => needed = value;
        if (isFetching)
        {
            playback.Play(new WatchTarget(PlaylistId: PlaylistId.Create("PL1")));
        }
        else
        {
            playback.Perform(new PlayerCommand.Load(VideoId.Create("abc"), null));
        }

        Assert.True(needed);
    }

    [Fact]
    public void ATrackThatPlaysOnAfterAPreRollAdIsNotHeldByALaterCall()
    {
        using PlaybackService playback = Service();
        playback.Perform(new PlayerCommand.Load(VideoId.Create("abc"), null));
        _player.IsAd = true;
        _player.IsPaused = false;
        playback.Handle(new PlaybackEvent.PlaybackChanged(IsPaused: false, Elapsed: 0));
        _player.IsAd = false;
        _player.Song = Song("abc");
        playback.Handle(new PlaybackEvent.SongChanged(Song("abc")));
        playback.Handle(new PlaybackEvent.TimeChanged(1));
        playback.CallChanged(isInCall: true);
        Assert.False(playback.IsStartHeld);
    }

    public enum HeldBeforeSound { EarlyPick, EarlyPlayOnRestored, ConfirmedSilent, PlayedIntoHold }

    [Theory]
    [InlineData(HeldBeforeSound.EarlyPick)]
    [InlineData(HeldBeforeSound.EarlyPlayOnRestored)]
    [InlineData(HeldBeforeSound.ConfirmedSilent)]
    [InlineData(HeldBeforeSound.PlayedIntoHold)]
    public void AStartHeldBeforeItSoundedGetsOnePlayAfterTheCall(HeldBeforeSound start)
    {
        _player.IsReady = start is HeldBeforeSound.ConfirmedSilent or HeldBeforeSound.PlayedIntoHold;
        _settings.LastPlayback = new LastPlayback(VideoId.Create("abc"), null, 42);
        using PlaybackService playback = Service();
        playback.Perform(start == HeldBeforeSound.EarlyPlayOnRestored
            ? new PlayerCommand.TogglePlay()
            : new PlayerCommand.Load(VideoId.Create("abc"), null));
        if (start == HeldBeforeSound.ConfirmedSilent)
        {
            _player.Song = Song("abc");
            playback.Handle(new PlaybackEvent.SongChanged(Song("abc")));
        }

        playback.CallChanged(isInCall: true);
        playback.ResumeLastSession();
        if (start == HeldBeforeSound.PlayedIntoHold)
        {
            _player.Song = Song("abc");
            playback.Handle(new PlaybackEvent.PlaybackChanged(IsPaused: false, Elapsed: 1));
        }

        Assert.DoesNotContain(new PlayerCommand.Play(), _player.Sent);
        playback.CallChanged(isInCall: false);
        Assert.Single(_player.Sent, static c => c is PlayerCommand.Play);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASecondCallBeforeTheReleasedStartSoundsHoldsItAgain(bool confirmed)
    {
        using PlaybackService playback = Service();
        playback.Perform(new PlayerCommand.Load(VideoId.Create("abc"), null));
        playback.CallChanged(isInCall: true);
        _player.IsPaused = true;
        if (confirmed)
        {
            _player.Song = Song("abc");
            playback.Handle(new PlaybackEvent.SongChanged(Song("abc")));
        }

        playback.CallChanged(isInCall: false);
        Assert.Equal(new PlayerCommand.Play(), _player.Sent[^1]);
        playback.CallChanged(isInCall: true);
        Assert.True(playback.IsStartHeld);
        Assert.Equal(new PlayerCommand.Pause(), _player.Sent[^1]);
        int secondEnd = _player.Sent.Count;
        playback.CallChanged(isInCall: false);
        Assert.Equal([new PlayerCommand.Play()], _player.Sent.Skip(secondEnd));
    }

    [Fact]
    public async Task ACallThatEndsBetweenAShufflesTwoFetchesLetsTheTrackPlay()
    {
        TaskCompletionSource gate = new();
        bool secondStageStarted = false;
        FakeCatalog catalog = new(Show([]), albumShuffle: new WatchTarget(PlaylistId: PlaylistId.Create("OLAK1")));
        using PlaybackService playback = new(_player, _settings, catalog, async _ =>
        {
            secondStageStarted = true;
            await gate.Task;
            return [VideoId.Create("abc")];
        }, timeProvider: _clock);
        playback.Shuffle(new MusicItem.AlbumItem(new Album("MPREb1", "A")));
        playback.CallChanged(isInCall: true);
        _context.WaitUntil(() => secondStageStarted);

        playback.CallChanged(isInCall: false);
        gate.SetResult();
        _context.WaitUntil(() => !playback.IsStartWaiting || _player.Sent.Count >= 2);
        await Task.CompletedTask;

        Assert.Equal(
            [new PlayerCommand.Pause(), new PlayerCommand.Load(VideoId.Create("abc"), PlaylistId.Create("OLAK1"))],
            _player.Sent);
        Assert.False(playback.IsStartHeld);
    }

    [Fact]
    public void NextOnAHeldPickReleasesItBeforeSkipping()
    {
        using PlaybackService playback = Service();
        Playing();
        playback.Perform(new PlayerCommand.Load(VideoId.Create("new"), null));
        playback.CallChanged(isInCall: true);
        _player.IsPaused = true;
        int mark = _player.Sent.Count;
        playback.Perform(new PlayerCommand.Next());
        Assert.Equal([new PlayerCommand.Play(), new PlayerCommand.Next()], _player.Sent.Skip(mark));
        Assert.False(playback.IsStartHeld);
    }

    public enum HeldFetchEnd { Next, Pause, AccountChange }

    [Theory]
    [InlineData(HeldFetchEnd.Next)]
    [InlineData(HeldFetchEnd.Pause)]
    [InlineData(HeldFetchEnd.AccountChange)]
    public async Task AHeldFetchAfterACommandOrAnAccountChange(HeldFetchEnd end)
    {
        TaskCompletionSource gate = new();
        bool resolved = false;
        using PlaybackService playback = Service(async _ =>
        {
            await gate.Task;
            resolved = true;
            return [VideoId.Create("abc")];
        });
        Playing();
        playback.Play(new WatchTarget(PlaylistId: PlaylistId.Create("PL1")));
        playback.CallChanged(isInCall: true);
        _player.IsPaused = true;
        int mark = _player.Sent.Count;
        switch (end)
        {
            case HeldFetchEnd.Next:
                playback.Perform(new PlayerCommand.Next());
                break;

            case HeldFetchEnd.Pause:
                playback.Perform(new PlayerCommand.Pause());
                break;

            case HeldFetchEnd.AccountChange:
                playback.ResetSession();
                break;
        }

        playback.CallChanged(isInCall: false);
        gate.SetResult();
        _context.WaitUntil(() => resolved);
        _context.Drain();
        await Task.CompletedTask;

        PlayerCommand[] after = [.. _player.Sent.Skip(mark)];
        switch (end)
        {
            case HeldFetchEnd.Next:
                Assert.Equal([new PlayerCommand.Next(), new PlayerCommand.Load(VideoId.Create("abc"), PlaylistId.Create("PL1"))], after);
                break;

            case HeldFetchEnd.Pause:
                Assert.Equal([new PlayerCommand.Pause()], after);
                break;

            case HeldFetchEnd.AccountChange:
                Assert.Empty(after);
                break;
        }

        Assert.False(playback.IsStartHeld);
    }

    [Fact]
    public void AnAccountChangeDropsAHeldPickMadeBeforeReadiness()
    {
        _player.IsReady = false;
        using PlaybackService playback = Service();
        playback.Perform(new PlayerCommand.Load(VideoId.Create("abc"), null));
        playback.CallChanged(isInCall: true);
        playback.ResetSession();
        playback.CallChanged(isInCall: false);
        playback.ResumeLastSession();
        Assert.Empty(_player.Sent);
        Assert.False(playback.IsStartHeld);
    }

    [Fact]
    public void ATrackThatSoundedAndWasPausedAgainBeforeConfirmationStillTimesOut()
    {
        using PlaybackService playback = Service();
        playback.Perform(new PlayerCommand.Load(VideoId.Create("abc"), null));
        _player.IsPaused = false;
        playback.Handle(new PlaybackEvent.PlaybackChanged(IsPaused: false, Elapsed: 0));
        _player.IsPaused = true;
        playback.Handle(new PlaybackEvent.PlaybackChanged(IsPaused: true, Elapsed: 0));
        Assert.True(playback.StartTimedOut());
    }

    [Fact]
    public void CallPausesPlayingMusicAndResumesAfter()
    {
        using PlaybackService playback = Service();
        Playing();
        playback.CallChanged(isInCall: true);
        Assert.Equal([new PlayerCommand.Pause()], _player.Sent);
        _player.IsPaused = true;
        playback.CallChanged(isInCall: false);
        Assert.Equal([new PlayerCommand.Pause(), new PlayerCommand.Play()], _player.Sent);
    }

    [Fact]
    public void CallKeepsThePauseWhenThePageStartsPlaying()
    {
        using PlaybackService playback = Service();
        PausedByCall(playback);
        _player.IsPaused = false;
        playback.Handle(new PlaybackEvent.PlaybackChanged(IsPaused: false, Elapsed: 3));
        playback.Handle(new PlaybackEvent.Ready());
        Assert.Equal([new PlayerCommand.Pause(), new PlayerCommand.Pause(), new PlayerCommand.Pause()], _player.Sent);
    }

    [Fact]
    public void UserPlayDuringACallIsNotPausedAgain()
    {
        using PlaybackService playback = Service();
        PausedByCall(playback);
        playback.Perform(new PlayerCommand.Play());
        _player.IsPaused = false;
        playback.Handle(new PlaybackEvent.PlaybackChanged(IsPaused: false, Elapsed: 3));
        Assert.Equal([new PlayerCommand.Pause(), new PlayerCommand.Play()], _player.Sent);
    }

    [Fact]
    public void CallDuringALoadPausesWhenThePageStartsPlaying()
    {
        using PlaybackService playback = Service();
        _player.Song = null;
        _player.IsPaused = true;
        playback.CallChanged(isInCall: true);
        Assert.Empty(_player.Sent);
        _player.IsPaused = false;
        playback.Handle(new PlaybackEvent.PlaybackChanged(IsPaused: false, Elapsed: 1));
        Assert.Equal([new PlayerCommand.Pause()], _player.Sent);
        _player.IsPaused = true;
        playback.CallChanged(isInCall: false);
        Assert.Equal([new PlayerCommand.Pause()], _player.Sent);
    }

    [Fact]
    public void UserPlayDuringALoadedCallIsNotPausedAgain()
    {
        using PlaybackService playback = Service();
        _player.Song = null;
        _player.IsPaused = true;
        playback.CallChanged(isInCall: true);
        playback.Perform(new PlayerCommand.Play());
        _player.IsPaused = false;
        playback.Handle(new PlaybackEvent.PlaybackChanged(IsPaused: false, Elapsed: 1));
        Assert.Equal([new PlayerCommand.Play()], _player.Sent);
    }

    [Fact]
    public void PauseIsNotHeldAfterTheCall()
    {
        using PlaybackService playback = Service();
        PausedByCall(playback);
        playback.CallChanged(isInCall: false);
        _player.IsPaused = false;
        playback.Handle(new PlaybackEvent.PlaybackChanged(IsPaused: false, Elapsed: 3));
        Assert.Equal([new PlayerCommand.Pause(), new PlayerCommand.Play()], _player.Sent);
    }

    [Fact]
    public void CallLeavesUserPausedMusicAlone()
    {
        using PlaybackService playback = Service();
        _player.Song = Song("abc");
        playback.CallChanged(isInCall: true);
        playback.CallChanged(isInCall: false);
        Assert.Empty(_player.Sent);
    }

    [Fact]
    public void CallIsIgnoredWhenTheFeatureIsOff()
    {
        _settings.PauseDuringCalls = false;
        Playing();
        using PlaybackService playback = Service();
        playback.CallChanged(isInCall: true);
        Assert.Empty(_player.Sent);
    }

    [Fact]
    public void NoResumeWhenResumeAfterCallIsOff()
    {
        using PlaybackService playback = Service();
        PausedByCall(playback);
        _settings.ResumeAfterCall = false;
        playback.CallChanged(isInCall: false);
        Assert.Equal([new PlayerCommand.Pause()], _player.Sent);
    }

    [Fact]
    public void NoResumeWhenTheTrackChanged()
    {
        using PlaybackService playback = Service();
        PausedByCall(playback);
        _player.Song = Song("other");
        playback.CallChanged(isInCall: false);
        Assert.Equal([new PlayerCommand.Pause()], _player.Sent);
    }

    [Fact]
    public void NoResumeWhenTheUserAlreadyPlayed()
    {
        using PlaybackService playback = Service();
        PausedByCall(playback);
        _player.IsPaused = false;
        playback.CallChanged(isInCall: false);
        Assert.Equal([new PlayerCommand.Pause()], _player.Sent);
    }

    public static TheoryData<PlayerCommand> UserCommands =>
    [
        new PlayerCommand.Play(),
        new PlayerCommand.Pause(),
        new PlayerCommand.TogglePlay(),
        new PlayerCommand.Next(),
        new PlayerCommand.Previous(),
        new PlayerCommand.Load(VideoId.Create("x"), null),
        new PlayerCommand.Resume(VideoId.Create("x"), null, 0),
        new PlayerCommand.PlayQueueItem(0),
    ];

    [Theory]
    [MemberData(nameof(UserCommands))]
    public void UserCommandsCancelTheResume(PlayerCommand command)
    {
        using PlaybackService playback = Service();
        PausedByCall(playback);
        playback.Perform(command);
        playback.CallChanged(isInCall: false);
        Assert.Equal([new PlayerCommand.Pause(), command], _player.Sent);
    }

    public static TheoryData<PlayerCommand> OtherCommands =>
    [
        new PlayerCommand.SetVolume(0.5),
        new PlayerCommand.ToggleMute(),
        new PlayerCommand.SetLike(LikeStatus.Like),
        new PlayerCommand.ToggleShuffle(),
        new PlayerCommand.CycleRepeat(),
        new PlayerCommand.Enqueue(new EquatableList<VideoId>([VideoId.Create("x")]), false),
        new PlayerCommand.Seek(5),
        new PlayerCommand.Skip(10),
    ];

    [Theory]
    [MemberData(nameof(OtherCommands))]
    public void OtherCommandsKeepTheResume(PlayerCommand command)
    {
        using PlaybackService playback = Service();
        PausedByCall(playback);
        playback.Perform(command);
        playback.CallChanged(isInCall: false);
        Assert.Equal([new PlayerCommand.Pause(), command, new PlayerCommand.Play()], _player.Sent);
    }

    [Fact]
    public void CancelCallResumeKeepsThePause()
    {
        using PlaybackService playback = Service();
        PausedByCall(playback);
        playback.CancelCallResume();
        playback.CallChanged(isInCall: false);
        Assert.Equal([new PlayerCommand.Pause()], _player.Sent);
    }

    [Fact]
    public void NoResumeWhenTheFeatureWasSwitchedOffDuringTheCall()
    {
        using PlaybackService playback = Service();
        PausedByCall(playback);
        _settings.PauseDuringCalls = false;
        playback.CallChanged(isInCall: false);
        Assert.Equal([new PlayerCommand.Pause()], _player.Sent);
    }

    [Fact]
    public void CallWatchReportsOnlyChanges()
    {
        using PlaybackService playback = Service();
        List<bool> reports = [];
        playback.OnCallWatchChanged = reports.Add;
        _player.Song = Song("abc");
        _player.IsPaused = false;
        playback.Handle(new PlaybackEvent.PlaybackChanged(IsPaused: false, Elapsed: 0));
        playback.Handle(new PlaybackEvent.TimeChanged(1));
        playback.CallChanged(isInCall: true);
        _player.IsPaused = true;
        playback.Handle(new PlaybackEvent.PlaybackChanged(IsPaused: true, Elapsed: 1));
        Assert.Equal([true], reports);
        playback.CancelCallResume();
        Assert.Equal([true], reports);
        playback.CallChanged(isInCall: false);
        Assert.Equal([true, false], reports);
    }

    [Theory]
    [InlineData(RemoteFailure.SessionEnded, 0)]
    [InlineData(RemoteFailure.Unauthorized, 1)]
    [InlineData(RemoteFailure.Transient, 1)]
    public async Task ABatchWithAFailedCollectionSendsNothing(RemoteFailure failure, int notices)
    {
        int resolved = 0;
        int said = 0;
        using PlaybackService playback = Service(_ =>
        {
            resolved++;
            if (resolved == 2)
            {
                throw new Rejected(failure);
            }

            return Task.FromResult<IReadOnlyList<VideoId>>([VideoId.Create("x")]);
        });
        playback.OnNotice = notice =>
        {
            if (notice is PlaybackNotice.CannotEnqueue)
            {
                said++;
            }
            else
            {
                Assert.Fail($"Unexpected notice: {notice}");
            }
        };
        WatchTarget[] targets =
        [
            new(PlaylistId: PlaylistId.Create("PL1")),
            new(PlaylistId: PlaylistId.Create("PL2")),
            new(PlaylistId: PlaylistId.Create("PL3")),
        ];
        playback.EnqueueCollection(targets, after: [VideoId.Create("a")], playNext: false);
        _context.Drain();
        await Task.CompletedTask;

        Assert.Equal(2, resolved);
        Assert.Equal(notices, said);
        Assert.Empty(_player.Sent);
    }

    [Fact]
    public async Task ABatchKeepsTheSongsThenEachCollectionInOrder()
    {
        using PlaybackService playback = Service(target =>
            Task.FromResult<IReadOnlyList<VideoId>>(target.PlaylistId == PlaylistId.Create("PL1")
                ? [VideoId.Create("b"), VideoId.Create("c")]
                : [VideoId.Create("d")]));
        playback.EnqueueCollection(
            [new WatchTarget(PlaylistId: PlaylistId.Create("PL1")), new WatchTarget(PlaylistId: PlaylistId.Create("PL2"))],
            after: [VideoId.Create("a")],
            playNext: true);
        await WaitUntilAsync(() => _player.Sent.Count > 0);
        Assert.Equal(
            [new PlayerCommand.Enqueue(new EquatableList<VideoId>([VideoId.Create("a"), VideoId.Create("b"), VideoId.Create("c"), VideoId.Create("d")]), true)],
            _player.Sent);
    }

    [Fact]
    public async Task ACollectionThatResolvesToNothingSaysSo()
    {
        int said = 0;
        using PlaybackService playback = Service(_ => Task.FromResult<IReadOnlyList<VideoId>>([]));
        playback.OnNotice = notice => { if (notice is PlaybackNotice.CannotEnqueue) said++; };
        playback.EnqueueCollection([new WatchTarget(PlaylistId: PlaylistId.Create("PL1"))], playNext: false);
        await WaitUntilAsync(() => said > 0);
        Assert.Equal(1, said);
        Assert.Empty(_player.Sent);
    }

    [Fact]
    public void QueueingWhileTheQueueIsLockedSaysSoAndAnEmptyBatchIsSilent()
    {
        int said = 0;
        using PlaybackService playback = Service();
        playback.OnNotice = notice => { if (notice is PlaybackNotice.CannotEnqueue) said++; };
        _player.IsAd = true;
        playback.Enqueue([], playNext: false);
        Assert.Equal(0, said);
        playback.Enqueue([VideoId.Create("a")], playNext: false);
        Assert.Equal(1, said);
        Assert.Empty(_player.Sent);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AStartThatNeverSoundedDoesNotPlayAfterALaterCall(bool released)
    {
        List<bool> watched = [];
        using PlaybackService playback = Service(silentStartLimit: TimeSpan.FromMilliseconds(20));
        playback.OnCallWatchChanged = watched.Add;
        playback.Perform(new PlayerCommand.Load(VideoId.Create("abc"), null));
        if (released)
        {
            playback.CallChanged(isInCall: true);
        }

        _player.IsPaused = true;
        _player.Song = Song("abc");
        playback.Handle(new PlaybackEvent.SongChanged(Song("abc")));
        if (released)
        {
            playback.CallChanged(isInCall: false);
        }

        _clock.Advance(TimeSpan.FromMilliseconds(200));
        Assert.False(watched[^1]);
        int mark = _player.Sent.Count;
        playback.CallChanged(isInCall: true);
        playback.CallChanged(isInCall: false);
        Assert.Equal(mark, _player.Sent.Count);
    }

    [Fact]
    public void ACancelledReloadDoesNotPlayAfterTheCall()
    {
        using PlaybackService playback = Service();
        _player.Song = Song("abc");
        _player.IsPaused = false;
        playback.Perform(new PlayerCommand.Load(VideoId.Create("abc"), null));
        playback.Perform(new PlayerCommand.Pause());
        int mark = _player.Sent.Count;
        playback.CallChanged(isInCall: true);
        Assert.Equal(new PlayerCommand.Pause(), _player.Sent[^1]);
        _player.IsPaused = true;
        playback.Handle(new PlaybackEvent.PlaybackChanged(IsPaused: true, Elapsed: 0));
        playback.CallChanged(isInCall: false);
        Assert.Equal([new PlayerCommand.Pause()], _player.Sent.Skip(mark));
    }

    [Fact]
    public void SwitchingTheFeatureOffMidCallReleasesTheHold()
    {
        List<bool> watched = [];
        using PlaybackService playback = Service();
        playback.OnCallWatchChanged = watched.Add;
        playback.CallChanged(isInCall: true);
        _settings.PauseDuringCalls = false;
        playback.CancelCallResume();
        Assert.False(watched[^1]);
    }
}
