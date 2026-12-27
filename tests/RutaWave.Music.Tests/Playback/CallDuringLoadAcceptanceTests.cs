using RutaWave.Music.Catalog;
using RutaWave.Music.Playback;
using RutaWave.Music.SharedKernel;
using RutaWave.Music.Tests.Library;
using Xunit;

namespace RutaWave.Music.Tests.Playback;

/// <summary>#310: a call that starts while a track is still on its way.</summary>
public sealed class CallDuringLoadAcceptanceTests : IDisposable
{
    private readonly SingleThreadedContext _context = SingleThreadedContext.Install();

    public void Dispose() => _context.Dispose();
    private sealed class CallPlayer : IPlayerPort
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

        /// <summary>Whether the last playback command leaves the page free to make sound.</summary>
        public bool WouldSound
        {
            get
            {
                for (int i = Sent.Count - 1; i >= 0; i--)
                {
                    switch (Sent[i])
                    {
                        case PlayerCommand.Load:
                        case PlayerCommand.Play:
                        case PlayerCommand.TogglePlay:
                        case PlayerCommand.Next:
                        case PlayerCommand.Previous:
                        case PlayerCommand.PlayQueueItem:
                            return true;

                        case PlayerCommand.Pause:
                        case PlayerCommand.Resume:
                            return false;
                    }
                }

                return false;
            }
        }

        public List<PlayerCommand> Loads => [.. Sent.Where(static c => c is PlayerCommand.Load)];

        public List<PlayerCommand> StartsSince(int mark) =>
            [.. Sent.Skip(mark).Where(static c =>
                c is PlayerCommand.Load or PlayerCommand.Resume or PlayerCommand.Play or PlayerCommand.TogglePlay)];
    }

    private sealed class CallSettingsDouble : IPlaybackSettings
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

    private sealed class ShuffleCatalog : ICatalogRepository
    {
        public Task<AlbumPage> AlbumAsync(BrowseTarget target, CancellationToken cancellationToken = default) =>
            Task.FromResult(new AlbumPage(
                new PageHeader("A", Shuffle: new WatchTarget(PlaylistId: PlaylistId.Create("OLAK1"))),
                Type: null,
                Year: null,
                AudioPlaylistId: null,
                Tracks: default,
                Shelves: default));

        public Task<PodcastPage> PodcastAsync(BrowseTarget target, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<BrowsePage> HomeAsync(string? paramsValue = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<BrowsePage> BrowseAsync(BrowseTarget target, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<Page<Shelf>> BrowseContinuationAsync(string token, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<ArtistPage> ArtistAsync(BrowseTarget target, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<PlaylistPage> PlaylistAsync(BrowseTarget target, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<Page<Track>> PlaylistContinuationAsync(string token, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<Page<Episode>> PodcastContinuationAsync(string token, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<ChartsPage> ChartsAsync(string? country = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<SearchResults> SearchAsync(string query, string? paramsValue = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<Page<MusicItem>> SearchContinuationAsync(string token, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<SearchSuggestions> SearchSuggestionsAsync(string input, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    public enum EarlierSong { None, Paused, Playing }
    public enum CollectionFetch { Playlist, AlbumShuffle }
    public enum SilentStart { ConfirmedNotPlaying, PreRollAd }
    public enum RememberedStart { Pick, PlayOnRestoredTrack }
    public enum NotAskedFor { RestoredPaused, PausedByUser, CancelledLoad }
    public enum NewPick { Track, Collection }
    public enum DropReason { AccountChange, FeatureOff, Unavailable, FetchFailed }

    private static readonly PlayerCommand.Load PickA = new(VideoId.Create("a"), null);

    private static SongInfo Info(string id) =>
        new(VideoId.Create(id), "T", "A", 200, new Uri($"https://music.youtube.com/watch?v={id}"));

    private readonly CallPlayer _player = new();
    private readonly CallSettingsDouble _settings = new();

    private PlaybackService Service(VideoId[]? fetched = null)
    {
        IReadOnlyList<VideoId> items = fetched ?? [VideoId.Create("b")];
        return new PlaybackService(_player, _settings, new ShuffleCatalog(), _ => Task.FromResult(items));
    }

    private void Have(EarlierSong earlier)
    {
        if (earlier == EarlierSong.None)
        {
            return;
        }

        _player.Song = Info("old");
        _player.IsPaused = earlier == EarlierSong.Paused;
    }

    private void StartCall(PlaybackService playback)
    {
        playback.CallChanged(isInCall: true);
        if (_player.Sent.Count > 0 && _player.Sent[^1] is PlayerCommand.Pause)
        {
            _player.IsPaused = true;
        }
    }

    private void Confirm(string id, PlaybackService playback)
    {
        SongInfo info = Info(id);
        _player.Song = info;
        _player.IsPaused = true;
        playback.Handle(new PlaybackEvent.SongChanged(info));
        playback.Handle(new PlaybackEvent.PlaybackChanged(IsPaused: true, Elapsed: 0));
    }

    private void ReportPlaying(PlaybackService playback)
    {
        _player.IsPaused = false;
        playback.Handle(new PlaybackEvent.PlaybackChanged(IsPaused: false, Elapsed: 1));
    }

    private Task WaitForLoadAsync(PlayerCommand command)
    {
        _context.WaitUntil(() => _player.Loads.Contains(command));
        return Task.CompletedTask;
    }

    [Theory]
    [InlineData(EarlierSong.None)]
    [InlineData(EarlierSong.Paused)]
    [InlineData(EarlierSong.Playing)]
    public void Ac1_ALoadingTrackIsHeldForTheWholeCall(EarlierSong earlier)
    {
        using PlaybackService playback = Service();
        Have(earlier);
        playback.Perform(PickA);
        StartCall(playback);
        Assert.False(_player.WouldSound);
        ReportPlaying(playback);
        Assert.False(_player.WouldSound);
    }

    [Theory]
    [InlineData(CollectionFetch.Playlist)]
    [InlineData(CollectionFetch.AlbumShuffle)]
    public async Task Ac2_ACollectionFetchedDuringTheCallDoesNotStart(CollectionFetch fetch)
    {
        using PlaybackService playback = Service();
        PlayerCommand expected;
        if (fetch == CollectionFetch.Playlist)
        {
            playback.Play(new WatchTarget(PlaylistId: PlaylistId.Create("PL1")));
            expected = new PlayerCommand.Load(VideoId.Create("b"), PlaylistId.Create("PL1"));
        }
        else
        {
            playback.Shuffle(new MusicItem.AlbumItem(new Album("MPREb1", "A")));
            expected = new PlayerCommand.Load(VideoId.Create("b"), PlaylistId.Create("OLAK1"));
        }

        StartCall(playback);
        await WaitForLoadAsync(expected);
        Assert.Equal([expected], _player.Loads);
        Assert.False(_player.WouldSound);
    }

    [Theory]
    [InlineData(RememberedStart.Pick)]
    [InlineData(RememberedStart.PlayOnRestoredTrack)]
    public void Ac3_AStartRememberedBeforeReadinessIsLoadedButHeld(RememberedStart start)
    {
        _player.IsReady = false;
        if (start == RememberedStart.PlayOnRestoredTrack)
        {
            _settings.LastPlayback = new LastPlayback(VideoId.Create("last"), null, 42);
        }

        using PlaybackService playback = Service();
        playback.Perform(start == RememberedStart.Pick ? PickA : new PlayerCommand.TogglePlay());
        StartCall(playback);
        playback.ResumeLastSession();
        PlayerCommand expected = start == RememberedStart.Pick
            ? PickA
            : new PlayerCommand.Resume(VideoId.Create("last"), null, 42);
        Assert.Contains(expected, _player.Sent);
        Assert.False(_player.WouldSound);
    }

    [Theory]
    [InlineData(SilentStart.ConfirmedNotPlaying)]
    [InlineData(SilentStart.PreRollAd)]
    public void Ac4_AStartThatHasNotSoundedYetIsPaused(SilentStart start)
    {
        using PlaybackService playback = Service();
        playback.Perform(PickA);
        if (start == SilentStart.ConfirmedNotPlaying)
        {
            SongInfo info = Info("a");
            _player.Song = info;
            playback.Handle(new PlaybackEvent.SongChanged(info));
        }
        else
        {
            _player.IsAd = true;
            _player.IsPaused = false;
            playback.Handle(new PlaybackEvent.PlaybackChanged(IsPaused: false, Elapsed: 0));
        }

        StartCall(playback);
        Assert.False(_player.WouldSound);
    }

    [Theory]
    [InlineData(EarlierSong.None, false)]
    [InlineData(EarlierSong.None, true)]
    [InlineData(EarlierSong.Paused, false)]
    [InlineData(EarlierSong.Paused, true)]
    [InlineData(EarlierSong.Playing, false)]
    [InlineData(EarlierSong.Playing, true)]
    public void Ac5_TheHeldTrackStartsExactlyOnceAfterTheCall(EarlierSong earlier, bool hasLoaded)
    {
        using PlaybackService playback = Service();
        Have(earlier);
        playback.Perform(PickA);
        int callStart = _player.Sent.Count;
        StartCall(playback);
        if (hasLoaded)
        {
            Confirm("a", playback);
        }

        Assert.Empty(_player.StartsSince(callStart));
        int callEnd = _player.Sent.Count;
        playback.CallChanged(isInCall: false);
        Assert.Equal([new PlayerCommand.Play()], _player.StartsSince(callEnd));
    }

    [Fact]
    public async Task Ac5_ACollectionFetchedDuringTheCallStartsAfterIt()
    {
        using PlaybackService playback = Service();
        playback.Play(new WatchTarget(PlaylistId: PlaylistId.Create("PL1")));
        StartCall(playback);
        await WaitForLoadAsync(new PlayerCommand.Load(VideoId.Create("b"), PlaylistId.Create("PL1")));
        int callEnd = _player.Sent.Count;
        playback.CallChanged(isInCall: false);
        Assert.Equal([new PlayerCommand.Play()], _player.StartsSince(callEnd));
    }

    [Fact]
    public async Task Ac5_ACollectionStillBeingFetchedAtTheEndOfTheCallStartsWhenItArrives()
    {
        using PlaybackService playback = Service();
        Have(EarlierSong.Playing);
        playback.Play(new WatchTarget(PlaylistId: PlaylistId.Create("PL1")));
        StartCall(playback);
        int callEnd = _player.Sent.Count;
        playback.CallChanged(isInCall: false);
        PlayerCommand.Load expected = new(VideoId.Create("b"), PlaylistId.Create("PL1"));
        await WaitForLoadAsync(expected);
        Assert.Equal([expected], _player.StartsSince(callEnd));
        Assert.True(_player.WouldSound);
    }

    [Fact]
    public async Task Ac6_WithResumeOffACollectionThatArrivesAfterTheCallStaysPaused()
    {
        _settings.ResumeAfterCall = false;
        using PlaybackService playback = Service();
        playback.Play(new WatchTarget(PlaylistId: PlaylistId.Create("PL1")));
        StartCall(playback);
        playback.CallChanged(isInCall: false);
        PlayerCommand.Load expected = new(VideoId.Create("b"), PlaylistId.Create("PL1"));
        await WaitForLoadAsync(expected);
        Assert.Equal([expected], _player.Loads);
        Assert.False(_player.WouldSound);
        playback.Perform(new PlayerCommand.Play());
        Assert.True(_player.WouldSound);
    }

    [Fact]
    public void Ac6_WithResumeOffTheTrackStaysPausedUntilPlay()
    {
        _settings.ResumeAfterCall = false;
        using PlaybackService playback = Service();
        playback.Perform(PickA);
        StartCall(playback);
        Confirm("a", playback);
        playback.CallChanged(isInCall: false);
        Assert.False(_player.WouldSound);
        playback.Perform(new PlayerCommand.Play());
        ReportPlaying(playback);
        Assert.True(_player.WouldSound);
    }

    [Theory]
    [InlineData(NotAskedFor.RestoredPaused)]
    [InlineData(NotAskedFor.PausedByUser)]
    [InlineData(NotAskedFor.CancelledLoad)]
    public void Ac7_ACallStartsNothingTheUserDidNotAskFor(NotAskedFor state)
    {
        PlaybackService playback;
        switch (state)
        {
            case NotAskedFor.RestoredPaused:
                _player.IsReady = false;
                _settings.LastPlayback = new LastPlayback(VideoId.Create("last"), null, 42);
                playback = Service();
                playback.ResumeLastSession();
                break;

            case NotAskedFor.PausedByUser:
                playback = Service();
                Have(EarlierSong.Playing);
                playback.Perform(new PlayerCommand.Pause());
                _player.IsPaused = true;
                break;

            default:
                playback = Service();
                playback.Perform(PickA);
                playback.Perform(new PlayerCommand.Pause());
                break;
        }

        using (playback)
        {
            int mark = _player.Sent.Count;
            StartCall(playback);
            playback.CallChanged(isInCall: false);
            Assert.Empty(_player.StartsSince(mark));
        }
    }

    [Fact]
    public void Ac8_PauseDuringTheCallCancelsTheStart()
    {
        using PlaybackService playback = Service();
        playback.Perform(PickA);
        StartCall(playback);
        playback.Perform(new PlayerCommand.Pause());
        int mark = _player.Sent.Count;
        playback.CallChanged(isInCall: false);
        Assert.Empty(_player.StartsSince(mark));
    }

    [Fact]
    public async Task Ac9_PlayWhileACollectionIsHeldDoesNotPlayTheEarlierTrack()
    {
        using PlaybackService playback = Service();
        Have(EarlierSong.Paused);
        playback.Play(new WatchTarget(PlaylistId: PlaylistId.Create("PL1")));
        StartCall(playback);
        int mark = _player.Sent.Count;
        playback.Perform(new PlayerCommand.Play());
        Assert.Empty(_player.StartsSince(mark));
        PlayerCommand.Load expected = new(VideoId.Create("b"), PlaylistId.Create("PL1"));
        await WaitForLoadAsync(expected);
        Assert.Equal([expected], _player.Loads);
        Assert.True(_player.WouldSound);
    }

    [Fact]
    public async Task Ac10_ANewCollectionPickedDuringTheCallReplacesTheHeldTrack()
    {
        using PlaybackService playback = Service();
        Have(EarlierSong.Playing);
        playback.Perform(PickA);
        StartCall(playback);
        int mark = _player.Sent.Count;
        playback.Play(new WatchTarget(PlaylistId: PlaylistId.Create("PL1")));
        playback.CallChanged(isInCall: false);
        Assert.Empty(_player.StartsSince(mark));
        PlayerCommand.Load expected = new(VideoId.Create("b"), PlaylistId.Create("PL1"));
        await WaitForLoadAsync(expected);
        Assert.Equal([expected], _player.StartsSince(mark));
        Assert.True(_player.WouldSound);
    }

    [Theory]
    [InlineData(NewPick.Track)]
    [InlineData(NewPick.Collection)]
    public async Task Ac10_ANewPickDuringTheCallPlaysAtOnce(NewPick pick)
    {
        using PlaybackService playback = Service();
        playback.Perform(PickA);
        StartCall(playback);
        PlayerCommand expected;
        if (pick == NewPick.Track)
        {
            expected = new PlayerCommand.Load(VideoId.Create("c"), null);
            playback.Perform(expected);
        }
        else
        {
            expected = new PlayerCommand.Load(VideoId.Create("b"), PlaylistId.Create("PL1"));
            playback.Play(new WatchTarget(PlaylistId: PlaylistId.Create("PL1")));
        }

        await WaitForLoadAsync(expected);
        Assert.True(_player.WouldSound);
        ReportPlaying(playback);
        Assert.True(_player.WouldSound);
        int callEnd = _player.Sent.Count;
        playback.CallChanged(isInCall: false);
        Assert.Empty(_player.StartsSince(callEnd));
    }

    [Theory]
    [InlineData(DropReason.AccountChange)]
    [InlineData(DropReason.FeatureOff)]
    [InlineData(DropReason.Unavailable)]
    [InlineData(DropReason.FetchFailed)]
    public async Task Ac14_NothingStartsOnceTheHeldStartIsDropped(DropReason reason)
    {
        int notices = 0;
        using PlaybackService playback = Service(fetched: []);
        playback.OnNotice = _ => notices++;
        Have(EarlierSong.Playing);
        if (reason == DropReason.FetchFailed)
        {
            playback.Play(new WatchTarget(PlaylistId: PlaylistId.Create("PL1")));
        }
        else
        {
            playback.Perform(PickA);
        }

        StartCall(playback);
        int mark = _player.Sent.Count;
        switch (reason)
        {
            case DropReason.AccountChange:
                playback.ResetSession();
                break;

            case DropReason.FeatureOff:
                _settings.PauseDuringCalls = false;
                playback.CancelCallResume();
                break;

            case DropReason.Unavailable:
                playback.Handle(new PlaybackEvent.Error(new PlayerError.Unavailable(VideoId.Create("a"))));
                break;

            case DropReason.FetchFailed:
                _context.WaitUntil(() => notices > 0);
                Assert.Equal(1, notices);
                break;
        }

        playback.CallChanged(isInCall: false);
        Assert.Empty(_player.StartsSince(mark));
    }
}
