using RutaWave.Auth;
using RutaWave.Music.Playback;
using RutaWave.Music.SharedKernel;
using Xunit;

namespace RutaWave.PlayerEngine.Tests;

public class EarlyStartTests
{
    private static PlayerEngine MakeEngine()
    {
        PlayerEngine engine = new(new FakePlayerWebViewFactory(), _ => Task.FromResult(true));
        engine.Target = (VideoId.Create("abc"), null);
        return engine;
    }

    private static SongInfo Song(string id) =>
        new(
            VideoId: VideoId.Create(id),
            Title: "T",
            Artist: "A",
            Duration: 100,
            Url: new Uri($"https://music.youtube.com/watch?v={id}"));

    [Fact]
    public void PauseOnAWaitingLoadHoldsItEvenIfThePageStarts()
    {
        PlayerEngine engine = MakeEngine();
        engine.StartsPlayback = true;
        engine.Send(new PlayerCommand.Pause());
        Assert.False(engine.StartsPlayback);
        Assert.True(engine.HoldsPause);
        engine.Send(new PlayerCommand.Play());
        Assert.True(engine.StartsPlayback);
        Assert.False(engine.HoldsPause);
    }

    [Fact]
    public void APageStartingUnderTheHoldKeepsTheIntent()
    {
        PlayerEngine engine = MakeEngine();
        engine.ResumeAt = 42;
        engine.HoldsPause = true;
        engine.Send(new PlayerCommand.Play());
        _ = engine.Handle(new BridgeMessage.Playback(false, 0));
        Assert.True(engine.StartsPlayback);
    }

    [Fact]
    public void ASnapshotUnderTheHoldSetsNoIntent()
    {
        PlayerEngine engine = MakeEngine();
        _ = engine.Handle(new BridgeMessage.Playback(false, 5));
        engine.HoldsPause = true;
        engine.SnapshotForRestore();
        Assert.False(engine.StartsPlayback);
    }

    [Fact]
    public void ReportsFromTheReplacedPageAreIgnored()
    {
        PlayerEngine engine = MakeEngine();
        engine.AwaitsDocument = true;
        engine.StartsPlayback = true;
        engine.HoldsPause = true;
        Assert.Null(engine.Handle(new BridgeMessage.Unavailable(VideoId.Create("old"))));
        Assert.Null(engine.Handle(new BridgeMessage.Playback(false, 3)));
        _ = engine.Handle(new BridgeMessage.Playback(true, 3));
        Assert.True(engine.StartsPlayback);
        Assert.True(engine.HoldsPause);
        engine.NavigationCommitted();
        Assert.NotNull(engine.Handle(new BridgeMessage.Playback(false, 0)));
    }

    [Fact]
    public void ARememberedPlayIsReleasedOnlyWhenTheSongCommits()
    {
        PlayerEngine engine = MakeEngine();
        engine.ResumeAt = 42;
        engine.HoldsPause = true;
        engine.Send(new PlayerCommand.Play());
        _ = engine.Handle(new BridgeMessage.Ready());
        Assert.True(engine.HoldsPause);
        engine.Commit(Song("abc"));
        Assert.Null(engine.ResumeAt);
        Assert.False(engine.HoldsPause);
    }

    [Fact]
    public void GivingUpRecoveryLeavesNoWatchdogAndStopsIgnoringThePage()
    {
        PlayerEngine engine = MakeEngine();
        engine.Start(new SessionIdentity.Guest());
        engine.Load(VideoId.Create("abc"), null);
        Assert.True(engine.HasWatchdog);
        engine.AwaitsDocument = true;
        engine.Attempts = PlayerRules.MaxReloadAttempts;
        Assert.Null(engine.NextRecoveryUrl());
        Assert.False(engine.HasWatchdog);
        Assert.False(engine.AwaitsDocument);
        engine.Stop();
    }

    [Fact]
    public async Task ASongFromTheReplacedPageIsNeverCommitted()
    {
        PlayerEngine engine = MakeEngine();
        engine.AwaitsDocument = true;
        Assert.Null(engine.Handle(new BridgeMessage.Song(Song("old"), null)));
        for (int i = 0; i < 50; i++)
        {
            await Task.Yield();
        }

        Assert.Null(engine.Song);
    }

    [Fact]
    public void OnlyACancelledLoadKeepsWaitingForTheNewPage()
    {
        PlayerEngine engine = MakeEngine();
        engine.AwaitsDocument = true;
        engine.NavigationFailed(new WebViewNavigationFailedEventArgs(isCancelled: true));
        Assert.True(engine.AwaitsDocument);
        engine.NavigationFailed(new WebViewNavigationFailedEventArgs(isCancelled: false));
        Assert.False(engine.AwaitsDocument);
    }

    [Fact]
    public void OnlyTheAwaitedNavigationEndsTheWait()
    {
        PlayerEngine engine = MakeEngine();
        object awaited = new();
        engine.AwaitedNavigation = awaited;
        engine.AwaitsDocument = true;
        engine.NavigationCommitted(new object());
        engine.NavigationFailed(new WebViewNavigationFailedEventArgs(isCancelled: false, navigation: new object()));
        Assert.True(engine.AwaitsDocument);
        engine.NavigationCommitted(awaited);
        Assert.False(engine.AwaitsDocument);
    }

    [Fact]
    public void APauseAfterAPreRollAdHoldsThroughALaterReload()
    {
        PlayerEngine engine = MakeEngine();
        engine.StartsPlayback = true;
        _ = engine.Handle(new BridgeMessage.Ready());
        _ = engine.Handle(new BridgeMessage.Ad(true));
        _ = engine.Handle(new BridgeMessage.Playback(false, 0));
        _ = engine.Handle(new BridgeMessage.Ad(false));
        engine.Send(new PlayerCommand.Pause());
        engine.NavigationCommitted();
        Assert.True(engine.HoldsPause);
    }

    [Fact]
    public void PauseWithNoWaitingStartSetsNoHold()
    {
        PlayerEngine engine = MakeEngine();
        _ = engine.Handle(new BridgeMessage.Ready());
        engine.Send(new PlayerCommand.Pause());
        Assert.False(engine.HoldsPause);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PlayBeforeThePageIsReadyWaitsAndReloadsOnlyAfterRecoveryGaveUp(bool loadInFlight)
    {
        PlayerEngine engine = MakeEngine();
        if (loadInFlight)
        {
            engine.Start(new SessionIdentity.Guest());
            engine.Load(VideoId.Create("abc"), null);
        }

        engine.Attempts = PlayerRules.MaxReloadAttempts;
        engine.Send(new PlayerCommand.Play());
        Assert.True(engine.StartsPlayback);
        Assert.Equal(loadInFlight ? PlayerRules.MaxReloadAttempts : 0, engine.Attempts);
        engine.Stop();
    }

    [Fact]
    public void StopForgetsTheNavigationUnderWay()
    {
        PlayerEngine engine = MakeEngine();
        engine.AwaitsDocument = true;
        engine.Stop();
        Assert.False(engine.AwaitsDocument);
    }

    [Fact]
    public void APauseDuringTheReloadThatFollowsAnAdIsHeld()
    {
        PlayerEngine engine = MakeEngine();
        engine.StartsPlayback = true;
        _ = engine.Handle(new BridgeMessage.Ad(true));
        _ = engine.Handle(new BridgeMessage.Playback(false, 0));
        engine.AwaitsDocument = true;
        engine.NavigationCommitted();
        engine.Send(new PlayerCommand.Pause());
        Assert.True(engine.HoldsPause);
    }
}
