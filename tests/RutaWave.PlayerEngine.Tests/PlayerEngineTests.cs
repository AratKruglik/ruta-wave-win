using RutaWave.Auth;
using RutaWave.Music.Playback;
using RutaWave.Music.SharedKernel;
using Xunit;

namespace RutaWave.PlayerEngine.Tests;

public class PlayerEngineTests
{
    private static SongInfo MakeSong(string id = "abc") =>
        new(
            VideoId: VideoId.Create(id),
            Title: "T",
            Artist: "A",
            Duration: 100,
            Url: new Uri($"https://music.youtube.com/watch?v={id}"),
            Album: null,
            ArtworkUrl: null,
            Elapsed: 0,
            IsPaused: false,
            PlaylistId: null);

    private static (PlayerEngine Engine, FakePlayerWebViewFactory Factory) MakeEngine()
    {
        FakePlayerWebViewFactory factory = new();
        PlayerEngine engine = new(factory, _ => Task.FromResult(true));
        return (engine, factory);
    }

    [Fact]
    public void TimeUpdateKeepsSong()
    {
        var (engine, _) = MakeEngine();
        SongInfo song = MakeSong();
        engine.Commit(song);
        PlaybackEvent? ev = engine.Handle(new BridgeMessage.Time(12));
        Assert.Equal(new PlaybackEvent.TimeChanged(12), ev);
        Assert.Equal(song, engine.Song);
        Assert.Equal(12, engine.Elapsed);
    }

    [Fact]
    public void ReadyAndPlayback()
    {
        var (engine, _) = MakeEngine();
        Assert.Equal(new PlaybackEvent.Ready(), engine.Handle(new BridgeMessage.Ready()));
        Assert.True(engine.IsReady);
        Assert.Equal(new PlaybackEvent.PlaybackChanged(false, 3), engine.Handle(new BridgeMessage.Playback(false, 3)));
        Assert.False(engine.IsPaused);
        Assert.Equal(3, engine.Elapsed);
    }

    [Fact]
    public void BufferingFlagFollowsMessagesAndResetsOnStop()
    {
        var (engine, _) = MakeEngine();
        Assert.Null(engine.Handle(new BridgeMessage.Buffering(true)));
        Assert.True(engine.IsBuffering);
        _ = engine.Handle(new BridgeMessage.Buffering(false));
        Assert.False(engine.IsBuffering);
        _ = engine.Handle(new BridgeMessage.Buffering(true));
        engine.Stop();
        Assert.False(engine.IsBuffering);
    }

    /// <summary>Windows only: the macOS views observe the engine itself.</summary>
    [Fact]
    public async Task ABufferingEdgeIsAnEventAndARepeatIsNot()
    {
        var (engine, _) = MakeEngine();
        using CancellationTokenSource cts = new(TimeSpan.FromSeconds(2));
        await using var enumerator = engine.Events(cts.Token).GetAsyncEnumerator(cts.Token);
        _ = engine.Handle(new BridgeMessage.Buffering(true));
        _ = engine.Handle(new BridgeMessage.Buffering(true));
        engine.Stop();
        Assert.True(await enumerator.MoveNextAsync());
        Assert.Equal(new PlaybackEvent.BufferingChanged(true), enumerator.Current);
        Assert.True(await enumerator.MoveNextAsync());
        Assert.Equal(new PlaybackEvent.BufferingChanged(false), enumerator.Current);
        Assert.True(await enumerator.MoveNextAsync());
        Assert.Equal(new PlaybackEvent.Stopped(), enumerator.Current);
    }

    [Fact]
    public async Task StopEmitsStopped()
    {
        var (engine, _) = MakeEngine();
        using CancellationTokenSource cts = new(TimeSpan.FromSeconds(2));
        await using var enumerator = engine.Events(cts.Token).GetAsyncEnumerator(cts.Token);
        engine.Stop();
        Assert.True(await enumerator.MoveNextAsync());
        Assert.Equal(new PlaybackEvent.Stopped(), enumerator.Current);
    }

    [Fact]
    public void RestartingSignedInKeepsThePlayer()
    {
        var (engine, _) = MakeEngine();
        engine.Start(new SessionIdentity.Personal());
        IPlayerWebView? first = engine.WebView;
        engine.Commit(MakeSong("a"));
        engine.Start(new SessionIdentity.Personal());
        Assert.Same(first, engine.WebView);
        Assert.Equal(VideoId.Create("a"), engine.Song?.VideoId);
        engine.Stop();
    }

    [Fact]
    public void SwitchingChannelRestartsThePlayer()
    {
        var (engine, _) = MakeEngine();
        engine.Start(new SessionIdentity.Personal());
        IPlayerWebView? first = engine.WebView;
        engine.Commit(MakeSong("a"));
        engine.Start(new SessionIdentity.Channel("123"));
        Assert.NotSame(first, engine.WebView);
        Assert.Null(engine.Song);
        engine.Stop();
    }

    [Fact]
    public void RestartingTheSameChannelKeepsThePlayer()
    {
        var (engine, _) = MakeEngine();
        engine.Start(new SessionIdentity.Channel("123"));
        IPlayerWebView? first = engine.WebView;
        engine.Start(new SessionIdentity.Channel("123"));
        Assert.Same(first, engine.WebView);
        engine.Stop();
    }

    [Fact]
    public async Task NewDocumentClearsAStuckAd()
    {
        var (engine, _) = MakeEngine();
        _ = engine.Handle(new BridgeMessage.Ad(true));
        using CancellationTokenSource cts = new(TimeSpan.FromSeconds(2));
        await using var enumerator = engine.Events(cts.Token).GetAsyncEnumerator(cts.Token);
        engine.NavigationCommitted();
        Assert.False(engine.IsAd);
        Assert.True(await enumerator.MoveNextAsync());
        Assert.Equal(new PlaybackEvent.AdChanged(false), enumerator.Current);
    }

    [Fact]
    public void DuplicateVideoIdEmitsNothing()
    {
        var (engine, _) = MakeEngine();
        engine.Commit(MakeSong("abc"));
        Assert.Null(engine.Handle(new BridgeMessage.Song(MakeSong("abc"), null)));
    }

    [Fact]
    public async Task SongMessageCommitsAfterArtworkResolves()
    {
        var (engine, _) = MakeEngine();
        using CancellationTokenSource cts = new(TimeSpan.FromSeconds(2));
        await using var enumerator = engine.Events(cts.Token).GetAsyncEnumerator(cts.Token);
        _ = engine.Handle(new BridgeMessage.Song(MakeSong("xyz"), null));
        Assert.True(await enumerator.MoveNextAsync());
        PlaybackEvent.SongChanged changed = Assert.IsType<PlaybackEvent.SongChanged>(enumerator.Current);
        Assert.Equal(VideoId.Create("xyz"), changed.Song.VideoId);
        Assert.Equal(VideoId.Create("xyz"), engine.Song?.VideoId);
    }

    [Fact]
    public async Task SongCommitsWithTheOriginalArtworkWhenTheReachabilityCheckThrows()
    {
        PlayerEngine engine = new(new FakePlayerWebViewFactory(), _ => throw new HttpRequestException());
        using CancellationTokenSource cts = new(TimeSpan.FromSeconds(2));
        await using var enumerator = engine.Events(cts.Token).GetAsyncEnumerator(cts.Token);
        Uri original = new("https://lh3.googleusercontent.com/a?sqp=1");
        SongInfo song = MakeSong("xyz") with { ArtworkUrl = new Uri("https://lh3.googleusercontent.com/a") };
        _ = engine.Handle(new BridgeMessage.Song(song, original));
        Assert.True(await enumerator.MoveNextAsync());
        PlaybackEvent.SongChanged changed = Assert.IsType<PlaybackEvent.SongChanged>(enumerator.Current);
        Assert.Equal(original, changed.Song.ArtworkUrl);
    }

    [Fact]
    public async Task EventsAfterDisposeEndAtOnce()
    {
        var (engine, _) = MakeEngine();
        engine.Dispose();
        using CancellationTokenSource cts = new(TimeSpan.FromSeconds(2));
        await using var enumerator = engine.Events(cts.Token).GetAsyncEnumerator(cts.Token);
        Assert.False(await enumerator.MoveNextAsync());
    }

    [Fact]
    public async Task EventsFanOutToAllConsumers()
    {
        var (engine, _) = MakeEngine();
        using CancellationTokenSource cts = new(TimeSpan.FromSeconds(2));
        await using var first = engine.Events(cts.Token).GetAsyncEnumerator(cts.Token);
        await using var second = engine.Events(cts.Token).GetAsyncEnumerator(cts.Token);
        _ = engine.Handle(new BridgeMessage.Ready());
        Assert.True(await first.MoveNextAsync());
        Assert.True(await second.MoveNextAsync());
        Assert.Equal(new PlaybackEvent.Ready(), first.Current);
        Assert.Equal(new PlaybackEvent.Ready(), second.Current);
    }

    [Fact]
    public void LoadBeforeStartIsIgnored()
    {
        var (engine, _) = MakeEngine();
        engine.Load(VideoId.Create("abc"), null);
        Assert.Null(engine.WebView);
    }

    [Fact]
    public void UnchangedLikeStatusEmitsNothing()
    {
        var (engine, _) = MakeEngine();
        Assert.Null(engine.Handle(new BridgeMessage.Like(LikeStatus.Indifferent, null)));
        Assert.Equal(new PlaybackEvent.LikeChanged(LikeStatus.Like), engine.Handle(new BridgeMessage.Like(LikeStatus.Like, null)));
        Assert.Null(engine.Handle(new BridgeMessage.Like(LikeStatus.Like, null)));
        Assert.Equal(LikeStatus.Like, engine.Like);
    }

    [Fact]
    public void NewMessagesUpdateStateAndEmitOneEvent()
    {
        var (engine, _) = MakeEngine();
        Assert.Equal(new PlaybackEvent.VolumeChanged(0.4, true), engine.Handle(new BridgeMessage.Volume(0.4, true)));
        Assert.Equal(0.4, engine.Volume);
        Assert.True(engine.IsMuted);
        Assert.Equal(new PlaybackEvent.LikeChanged(LikeStatus.Like), engine.Handle(new BridgeMessage.Like(LikeStatus.Like, null)));
        Assert.Equal(LikeStatus.Like, engine.Like);
        Assert.Equal(new PlaybackEvent.RepeatChanged(RepeatMode.All), engine.Handle(new BridgeMessage.Repeat(RepeatMode.All)));
        Assert.Equal(RepeatMode.All, engine.RepeatMode);
        Assert.Equal(new PlaybackEvent.ShuffleChanged(true), engine.Handle(new BridgeMessage.Shuffle(true)));
        Assert.True(engine.IsShuffled);
        QueueEntry[] items = [new(VideoId.Create("abc"), "T", "A", null, 1, true)];
        PlaybackEvent.QueueChanged queueChanged = Assert.IsType<PlaybackEvent.QueueChanged>(engine.Handle(new BridgeMessage.Queue(new EquatableList<QueueEntry>(items), 0)));
        Assert.Equal(items, queueChanged.Queue);
        Assert.Equal(items, engine.Queue);
        Assert.Equal(new PlaybackEvent.AdChanged(true), engine.Handle(new BridgeMessage.Ad(true)));
        Assert.True(engine.IsAd);
        Assert.Equal(new PlaybackEvent.Error(new PlayerError.Unavailable(VideoId.Create("abc"))), engine.Handle(new BridgeMessage.Unavailable(VideoId.Create("abc"))));
    }

    [Fact]
    public async Task GuestLikeIsRefusedWithoutCallingRate()
    {
        var (engine, _) = MakeEngine();
        int calls = 0;
        engine.Rate = (_, _) =>
        {
            calls++;
            return Task.CompletedTask;
        };
        engine.Commit(MakeSong());
        using CancellationTokenSource cts = new(TimeSpan.FromSeconds(2));
        await using var enumerator = engine.Events(cts.Token).GetAsyncEnumerator(cts.Token);
        engine.Send(new PlayerCommand.SetLike(LikeStatus.Like));
        Assert.True(await enumerator.MoveNextAsync());
        Assert.Equal(new PlaybackEvent.Error(new PlayerError.SignInRequired()), enumerator.Current);
        Assert.Equal(0, calls);
        Assert.Equal(LikeStatus.Indifferent, engine.Like);
    }

    [Fact]
    public async Task SignedInLikeGoesThroughRate()
    {
        var (engine, _) = MakeEngine();
        engine.Start(new SessionIdentity.Personal());
        List<VideoId> rated = [];
        engine.Rate = (id, _) =>
        {
            rated.Add(id);
            return Task.CompletedTask;
        };
        engine.Commit(MakeSong("abc"));
        using CancellationTokenSource cts = new(TimeSpan.FromSeconds(2));
        await using var enumerator = engine.Events(cts.Token).GetAsyncEnumerator(cts.Token);
        engine.Send(new PlayerCommand.SetLike(LikeStatus.Dislike));
        Assert.True(await enumerator.MoveNextAsync());
        Assert.Equal(new PlaybackEvent.LikeChanged(LikeStatus.Dislike), enumerator.Current);
        Assert.Equal([VideoId.Create("abc")], rated);
        Assert.Equal(LikeStatus.Dislike, engine.Like);
        Assert.Null(engine.Handle(new BridgeMessage.Like(LikeStatus.Indifferent, VideoId.Create("abc"))));
        Assert.Equal(LikeStatus.Dislike, engine.Like);
        Assert.Null(engine.Handle(new BridgeMessage.Like(LikeStatus.Like, VideoId.Create("def"))));
        engine.Commit(MakeSong("def"));
        Assert.Equal(LikeStatus.Like, engine.Like);
        engine.Stop();
    }

    [Fact]
    public void CommandsBeforeStartAreIgnored()
    {
        var (engine, _) = MakeEngine();
        engine.Send(new PlayerCommand.Play());
        engine.Send(new PlayerCommand.Seek(10));
        engine.Send(new PlayerCommand.RemoveQueueItem(0));
        Assert.Null(engine.WebView);
    }

    [Fact]
    public void UntrustedOriginMessagesAreDropped()
    {
        var (engine, factory) = MakeEngine();
        engine.Start(new SessionIdentity.Guest());
        factory.Last.RaiseMessage("""{"type":"ready"}""", isMainFrame: false);
        Assert.False(engine.IsReady);
        factory.Last.RaiseMessage("""{"type":"ready"}""", host: "evil.example");
        Assert.False(engine.IsReady);
        factory.Last.RaiseMessage("""{"type":"ready"}""", scheme: "http");
        Assert.False(engine.IsReady);
        factory.Last.RaiseMessage("""{"type":"ready"}""", port: 8443);
        Assert.False(engine.IsReady);
        factory.Last.RaiseMessage("""{"type":"ready"}""");
        Assert.True(engine.IsReady);
        engine.Stop();
    }
}
