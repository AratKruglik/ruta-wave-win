using RutaWave.Auth;
using RutaWave.Music.Playback;
using RutaWave.Music.SharedKernel;
using Xunit;

namespace RutaWave.PlayerEngine.Tests;

public class RestartAcceptanceTests
{
    private static SongInfo MakeSong() =>
        new(
            VideoId: VideoId.Create("abc"),
            Title: "T",
            Artist: "A",
            Duration: 100,
            Url: new Uri("https://music.youtube.com/watch?v=abc"),
            PlaylistId: PlaylistId.Create("PL1"));

    private static (PlayerEngine Engine, FakePlayerWebViewFactory Factory) MakePlayingEngine()
    {
        FakePlayerWebViewFactory factory = new();
        PlayerEngine engine = new(factory, _ => Task.FromResult(true), timeProvider: new ManualTimeProvider());
        engine.Start(new SessionIdentity.Guest());
        engine.Load(VideoId.Create("abc"), PlaylistId.Create("PL1"));
        factory.Last.RaiseCommitted(engine.AwaitedNavigation);
        _ = engine.Handle(new BridgeMessage.Ready());
        engine.Commit(MakeSong());
        _ = engine.Handle(new BridgeMessage.Playback(IsPaused: false, Elapsed: 42));
        _ = engine.Handle(new BridgeMessage.Queue(new EquatableList<QueueEntry>(
        [
            new(VideoId.Create("abc"), "T", "A", null, 100, IsCurrent: true),
            new(VideoId.Create("def"), "T2", "A2", null, 100, IsCurrent: false),
            new(VideoId.Create("ghi"), "T3", "A3", null, 100, IsCurrent: false),
        ]), 0));
        return (engine, factory);
    }

    [Fact]
    public void Ac4_RestartAfterRecoveryGaveUpBringsBackTrackPositionAndQueue()
    {
        var (engine, factory) = MakePlayingEngine();
        FakePlayerWebView crashed = factory.Last;
        for (int i = 0; i <= PlayerRules.MaxReloadAttempts; i++)
        {
            crashed.RaiseCrashed();
        }

        engine.Restart();

        Assert.Equal(2, factory.Created.Count);
        Assert.True(crashed.Disposed);
        Assert.Equal("https://music.youtube.com/watch?v=abc", Assert.Single(factory.Last.Navigations).AbsoluteUri);

        factory.Last.RaiseCommitted(engine.AwaitedNavigation);
        _ = engine.Handle(new BridgeMessage.Ready());
        engine.Commit(MakeSong());

        Assert.Contains(("seekTo", "[42]"), factory.Last.Calls);
        Assert.Contains(("play", "[]"), factory.Last.Calls);
        Assert.Contains(("append", """[["def","ghi"]]"""), factory.Last.Calls);
        engine.Stop();
    }

    [Fact]
    public void Ac5_RestartWithoutATrackRecreatesAPlayerThatAcceptsALoad()
    {
        FakePlayerWebViewFactory factory = new();
        PlayerEngine engine = new(factory, _ => Task.FromResult(true), timeProvider: new ManualTimeProvider());
        engine.Start(new SessionIdentity.Personal());

        engine.Restart();

        Assert.Equal(2, factory.Created.Count);
        Assert.True(factory.Created[0].Disposed);
        Assert.Equal(new SessionIdentity.Personal(), factory.Last.Identity);
        Assert.Empty(factory.Last.Navigations);

        engine.Load(VideoId.Create("abc"), null);

        Assert.Single(factory.Last.Navigations);
        engine.Stop();
    }

    [Fact]
    public void Ac6_RestartAfterAnIdentityChangeRestoresNothingOfThePreviousTrack()
    {
        var (engine, factory) = MakePlayingEngine();
        factory.Last.RaiseCrashed();
        engine.Start(new SessionIdentity.Personal());

        engine.Restart();

        Assert.Equal(3, factory.Created.Count);
        Assert.Equal(new SessionIdentity.Personal(), factory.Last.Identity);
        Assert.Empty(factory.Last.Navigations);
        engine.Stop();
    }
}
