using RutaWave.Auth;
using RutaWave.Music.Playback;
using RutaWave.Music.SharedKernel;
using Xunit;

namespace RutaWave.PlayerEngine.Tests;

public class RecoveryTests
{
    private static SongInfo MakeSong(string id = "abc") =>
        new(
            VideoId: VideoId.Create(id),
            Title: "T",
            Artist: "A",
            Duration: 100,
            Url: new Uri($"https://music.youtube.com/watch?v={id}"),
            PlaylistId: PlaylistId.Create("PL1"));

    private static (PlayerEngine Engine, FakePlayerWebViewFactory Factory, ManualTimeProvider Time) MakeEngine()
    {
        FakePlayerWebViewFactory factory = new();
        ManualTimeProvider time = new();
        PlayerEngine engine = new(factory, _ => Task.FromResult(true), timeProvider: time);
        return (engine, factory, time);
    }

    [Fact]
    public void CommittedSongBecomesTheRecoveryTarget()
    {
        var (engine, _, _) = MakeEngine();
        engine.Commit(MakeSong("xyz"));
        Assert.Equal(VideoId.Create("xyz"), engine.Target?.VideoId);
        Assert.Equal(PlaylistId.Create("PL1"), engine.Target?.PlaylistId);
    }

    // YouTube leaves the list out of the address it reports to a guest.
    [Fact]
    public void ASongReportedWithoutAListKeepsTheLoadedOne()
    {
        var (engine, _, _) = MakeEngine();
        engine.Start(new SessionIdentity.Guest());
        engine.Load(VideoId.Create("abc"), PlaylistId.Create("OLAK1"));
        engine.Commit(MakeSong("abc") with { PlaylistId = null });
        Assert.Equal(PlaylistId.Create("OLAK1"), engine.Song?.PlaylistId);
        engine.Commit(MakeSong("next") with { PlaylistId = null });
        Assert.Equal(PlaylistId.Create("OLAK1"), engine.Song?.PlaylistId);
        Assert.Equal((VideoId.Create("next"), PlaylistId.Create("OLAK1")), engine.Target);
    }

    [Fact]
    public void ATrackLoadedWithoutAListHasNone()
    {
        var (engine, _, _) = MakeEngine();
        engine.Start(new SessionIdentity.Guest());
        engine.Load(VideoId.Create("old"), PlaylistId.Create("OLAK1"));
        engine.Commit(MakeSong("old"));
        engine.Load(VideoId.Create("abc"), null);
        engine.Commit(MakeSong("abc") with { PlaylistId = null });
        Assert.Null(engine.Song?.PlaylistId);
    }

    // The reload itself goes without the list, because the queue is added back by hand.
    [Fact]
    public void ASongKeepsItsListAfterACrash()
    {
        var (engine, _, _) = MakeEngine();
        engine.Start(new SessionIdentity.Guest());
        engine.Load(VideoId.Create("abc"), PlaylistId.Create("OLAK1"));
        engine.Commit(MakeSong("abc") with { PlaylistId = null });
        _ = engine.Handle(new BridgeMessage.Queue(new EquatableList<QueueEntry>(
        [
            new QueueEntry(VideoId.Create("abc"), "T", "A", null, 1, true),
            new QueueEntry(VideoId.Create("next"), "T", "A", null, 1, false),
        ]), 0));
        engine.SnapshotForRestore();
        Assert.Null(engine.Target?.PlaylistId);
        engine.Commit(MakeSong("abc") with { PlaylistId = null });
        Assert.Equal(PlaylistId.Create("OLAK1"), engine.Song?.PlaylistId);
    }

    [Fact]
    public void ReloadsAreCappedAndUseTheTarget()
    {
        var (engine, _, _) = MakeEngine();
        engine.Commit(MakeSong("xyz"));
        for (int i = 0; i < PlayerRules.MaxReloadAttempts; i++)
        {
            Assert.Equal("https://music.youtube.com/watch?v=xyz&list=PL1", engine.NextRecoveryUrl()?.AbsoluteUri);
        }

        Assert.Null(engine.NextRecoveryUrl());
    }

    [Fact]
    public void NoTargetMeansNoRecovery()
    {
        var (engine, _, _) = MakeEngine();
        Assert.Null(engine.NextRecoveryUrl());
    }

    [Fact]
    public void CommittingASongResetsTheAttemptCount()
    {
        var (engine, _, _) = MakeEngine();
        engine.Commit(MakeSong());
        _ = engine.NextRecoveryURL_Helper();
        Assert.Equal(1, engine.Attempts);
        engine.Commit(MakeSong("def"));
        Assert.Equal(0, engine.Attempts);
    }

    [Fact]
    public void RestoreCommitKeepsTheAttemptCount()
    {
        var (engine, _, _) = MakeEngine();
        engine.Commit(MakeSong());
        _ = engine.NextRecoveryUrl();
        engine.ResumeAt = 42;
        engine.Commit(MakeSong());
        Assert.Equal(1, engine.Attempts);
    }

    [Fact]
    public void ReloadingTheCurrentSongEndsTheWatchdog()
    {
        var (engine, factory, _) = MakeEngine();
        engine.Start(new SessionIdentity.Guest());
        engine.Load(VideoId.Create("abc"), PlaylistId.Create("PL1"));
        engine.Commit(MakeSong());
        factory.Last.RaiseCommitted();
        _ = engine.NextRecoveryUrl();
        Assert.Null(engine.Handle(new BridgeMessage.Song(MakeSong(), null)));
        Assert.True(engine.IsWatchdogCancelled);
        Assert.Equal(1, engine.Attempts);
        engine.Stop();
    }

    [Fact]
    public async Task RestoreBypassesTheSongDedupe()
    {
        var (engine, _, _) = MakeEngine();
        engine.Commit(MakeSong());
        Assert.Null(engine.Handle(new BridgeMessage.Song(MakeSong(), null)));
        engine.ResumeAt = 42;
        using CancellationTokenSource cts = new(TimeSpan.FromSeconds(2));
        await using var enumerator = engine.Events(cts.Token).GetAsyncEnumerator(cts.Token);
        _ = engine.Handle(new BridgeMessage.Song(MakeSong(), null));
        Assert.True(await enumerator.MoveNextAsync());
        PlaybackEvent.SongChanged changed = Assert.IsType<PlaybackEvent.SongChanged>(enumerator.Current);
        Assert.Equal(VideoId.Create("abc"), changed.Song.VideoId);
        Assert.Null(engine.ResumeAt);
    }

    [Fact]
    public void AdTimeIsNotRecorded()
    {
        var (engine, _, _) = MakeEngine();
        _ = engine.Handle(new BridgeMessage.Time(30));
        _ = engine.Handle(new BridgeMessage.Ad(true));
        _ = engine.Handle(new BridgeMessage.Time(5));
        _ = engine.Handle(new BridgeMessage.Playback(false, 6));
        Assert.Equal(30, engine.Position);
        Assert.Equal(6, engine.Elapsed);
        _ = engine.Handle(new BridgeMessage.Ad(false));
        _ = engine.Handle(new BridgeMessage.Time(31));
        Assert.Equal(31, engine.Position);
    }

    [Fact]
    public void CrashRemembersThePositionAndStopClearsRecovery()
    {
        var (engine, _, _) = MakeEngine();
        engine.Commit(MakeSong());
        _ = engine.Handle(new BridgeMessage.Time(77));
        Assert.Equal(77, engine.Position);
        engine.Stop();
        Assert.Null(engine.Target);
        Assert.Equal(0, engine.Attempts);
        Assert.Null(engine.ResumeAt);
        Assert.Equal(0, engine.Position);
    }

    [Fact]
    public void RepeatedSongReportsAfterARestoreKeepTheCrashCap()
    {
        var (engine, _, _) = MakeEngine();
        engine.Commit(MakeSong());
        _ = engine.NextRecoveryUrl();
        engine.ResumeAt = 42;
        engine.Commit(MakeSong());
        _ = engine.Handle(new BridgeMessage.Song(MakeSong(), null));
        _ = engine.Handle(new BridgeMessage.Song(MakeSong(), null));
        Assert.Equal(1, engine.Attempts);
        _ = engine.NextRecoveryUrl();
        Assert.Null(engine.NextRecoveryUrl());
    }

    [Fact]
    public void SecondCrashKeepsTheFirstSnapshot()
    {
        var (engine, _, _) = MakeEngine();
        engine.Commit(MakeSong());
        engine.Position = 77;
        _ = engine.Handle(new BridgeMessage.Queue(new EquatableList<QueueEntry>(
        [
            new(VideoId.Create("abc"), "T", "A", null, 1, IsCurrent: true),
            new(VideoId.Create("def"), "T", "A", null, 1, IsCurrent: false),
        ]), 0));
        engine.SnapshotForRestore();
        Assert.Equal(77, engine.ResumeAt);
        Assert.Equal([VideoId.Create("def")], engine.ResumeQueue);
        Assert.Null(engine.Target?.PlaylistId);
        engine.Position = 2;
        _ = engine.Handle(new BridgeMessage.Queue(new EquatableList<QueueEntry>([]), 0));
        engine.SnapshotForRestore();
        Assert.Equal(77, engine.ResumeAt);
        Assert.Equal([VideoId.Create("def")], engine.ResumeQueue);
    }

    [Fact]
    public void PlayAfterAForeignNavigationWaitsForThePageInsteadOfReloading()
    {
        var (engine, factory, _) = MakeEngine();
        engine.Start(new SessionIdentity.Guest());
        engine.Load(VideoId.Create("abc"), PlaylistId.Create("PL1"));
        factory.Last.RaiseCommitted(engine.AwaitedNavigation);
        engine.Commit(MakeSong());
        factory.Last.RaiseCommitted();
        engine.Attempts = 1;
        engine.StartsPlayback = false;
        engine.Send(new PlayerCommand.Play());
        Assert.True(engine.StartsPlayback);
        Assert.Equal(1, engine.Attempts);
        Assert.Single(factory.Last.Navigations);
        engine.Stop();
    }

    [Fact]
    public void GivingUpCancelsTheWatchdog()
    {
        var (engine, factory, _) = MakeEngine();
        engine.Start(new SessionIdentity.Guest());
        engine.Load(VideoId.Create("abc"), PlaylistId.Create("PL1"));
        Assert.True(engine.HasWatchdog);
        engine.Attempts = PlayerRules.MaxReloadAttempts;
        Assert.Null(engine.NextRecoveryUrl());
        Assert.False(engine.HasWatchdog);
        engine.Stop();
    }

    [Fact]
    public void StablePlaybackEndsTheFailureStreak()
    {
        var (engine, _, time) = MakeEngine();
        engine.Commit(MakeSong());
        engine.Attempts = 1;
        _ = engine.Handle(new BridgeMessage.Time(5));
        Assert.Equal(1, engine.Attempts);
        time.Advance(PlayerRules.StablePlayback);
        _ = engine.Handle(new BridgeMessage.Time(6));
        Assert.Equal(0, engine.Attempts);
    }

    [Fact]
    public void RequestedVolumeIsRememberedAndClamped()
    {
        var (engine, _, _) = MakeEngine();
        Assert.Null(engine.RequestedVolume);
        engine.Send(new PlayerCommand.SetVolume(0.5));
        Assert.Equal(0.5, engine.RequestedVolume);
        engine.Send(new PlayerCommand.SetVolume(3));
        Assert.Equal(1, engine.RequestedVolume);
        engine.Send(new PlayerCommand.SetVolume(double.NaN));
        Assert.Equal(1, engine.RequestedVolume);
        engine.Stop();
        Assert.Equal(1, engine.RequestedVolume);
    }

    [Fact]
    public void SupersededNavigationsAreNotFailures()
    {
        Assert.True(PlayerRules.IsIgnorableNavigationError(new WebViewNavigationFailedEventArgs(isCancelled: true)));
        Assert.False(PlayerRules.IsIgnorableNavigationError(new WebViewNavigationFailedEventArgs(isCancelled: false, errorCode: -1009)));
    }

    [Fact]
    public async Task SimulatedRendererCrashEmitsErrorReloadsSeeksAndReappendsQueueTail()
    {
        var (engine, factory, _) = MakeEngine();
        engine.Start(new SessionIdentity.Guest());
        engine.Load(VideoId.Create("abc"), PlaylistId.Create("PL1"));
        factory.Last.RaiseCommitted(engine.AwaitedNavigation);
        _ = engine.Handle(new BridgeMessage.Ready());
        engine.Commit(MakeSong("abc"));
        _ = engine.Handle(new BridgeMessage.Playback(IsPaused: false, Elapsed: 42));
        _ = engine.Handle(new BridgeMessage.Queue(new EquatableList<QueueEntry>(
        [
            new(VideoId.Create("abc"), "T", "A", null, 100, IsCurrent: true),
            new(VideoId.Create("def"), "T2", "A2", null, 100, IsCurrent: false),
            new(VideoId.Create("ghi"), "T3", "A3", null, 100, IsCurrent: false),
        ]), 0));

        using CancellationTokenSource cts = new(TimeSpan.FromSeconds(2));
        await using var enumerator = engine.Events(cts.Token).GetAsyncEnumerator(cts.Token);

        int navsBefore = factory.Last.Navigations.Count;
        factory.Last.RaiseCrashed();

        Assert.True(await enumerator.MoveNextAsync());
        Assert.Equal(new PlaybackEvent.Error(new PlayerError.ContentProcessCrashed()), enumerator.Current);
        Assert.Equal(navsBefore + 1, factory.Last.Navigations.Count);
        Assert.Equal("https://music.youtube.com/watch?v=abc", factory.Last.Navigations[^1].AbsoluteUri);

        // Reload finishes and commits the same track.
        factory.Last.RaiseCommitted();
        _ = engine.Handle(new BridgeMessage.Ready());
        engine.Commit(MakeSong("abc"));

        Assert.Contains(("seekTo", "[42]"), factory.Last.Calls);
        Assert.Contains(("append", """[["def","ghi"]]"""), factory.Last.Calls);
        engine.Stop();
    }

    [Fact]
    public void ThirdFailureInOneStreakGivesUpWithoutAnotherReload()
    {
        var (engine, factory, _) = MakeEngine();
        engine.Start(new SessionIdentity.Guest());
        engine.Load(VideoId.Create("abc"), PlaylistId.Create("PL1"));
        Assert.Single(factory.Last.Navigations);

        // First crash -> reload attempt 1
        factory.Last.RaiseCrashed();
        Assert.Equal(2, factory.Last.Navigations.Count);
        Assert.Equal(1, engine.Attempts);

        // Second crash -> reload attempt 2
        factory.Last.RaiseCrashed();
        Assert.Equal(3, factory.Last.Navigations.Count);
        Assert.Equal(2, engine.Attempts);

        // Third crash -> gives up, no further reload
        factory.Last.RaiseCrashed();
        Assert.Equal(3, factory.Last.Navigations.Count);
        Assert.False(engine.HasWatchdog);
        Assert.False(engine.AwaitsDocument);
        engine.Stop();
    }

    [Fact]
    public void RestartAfterAnotherTrackWasLoadedDuringTheOutagePlaysItFromTheStart()
    {
        var (engine, factory, _) = MakeEngine();
        engine.Start(new SessionIdentity.Guest());
        engine.Load(VideoId.Create("abc"), null);
        factory.Last.RaiseCommitted(engine.AwaitedNavigation);
        _ = engine.Handle(new BridgeMessage.Ready());
        engine.Commit(MakeSong());
        _ = engine.Handle(new BridgeMessage.Playback(IsPaused: false, Elapsed: 42));
        factory.Last.RaiseCrashed();
        engine.Load(VideoId.Create("def"), null);

        engine.Restart();
        factory.Last.RaiseCommitted(engine.AwaitedNavigation);
        _ = engine.Handle(new BridgeMessage.Ready());
        engine.Commit(MakeSong("def"));

        Assert.DoesNotContain(factory.Last.Calls, call => call.Action == "seekTo");
        Assert.True(engine.StartsPlayback);
        engine.Stop();
    }

    [Fact]
    public void RestartAfterALoadThatNeverSawAFirstStartDoesNotPauseTheTrack()
    {
        var (engine, factory, _) = MakeEngine();
        engine.Start(new SessionIdentity.Guest());
        engine.Load(VideoId.Create("abc"), null);

        engine.Restart();

        Assert.Single(factory.Last.Navigations);
        Assert.True(engine.StartsPlayback);
        Assert.False(engine.HoldsPause);
        Assert.Null(engine.ResumeAt);
        engine.Stop();
    }

    [Fact]
    public void LateEventsOfTheWebViewReplacedByRestartChangeNothing()
    {
        var (engine, factory, _) = MakeEngine();
        engine.Start(new SessionIdentity.Guest());
        engine.Load(VideoId.Create("abc"), null);
        FakePlayerWebView old = factory.Last;
        old.RaiseCommitted(engine.AwaitedNavigation);
        _ = engine.Handle(new BridgeMessage.Ready());

        engine.Restart();
        old.RaiseCommitted(engine.AwaitedNavigation);
        old.RaiseMessage("""{"type":"ready"}""");
        old.RaiseCrashed();

        Assert.False(engine.IsReady);
        Assert.True(engine.AwaitsDocument);
        Assert.Single(factory.Last.Navigations);
        engine.Stop();
    }

    [Fact]
    public void RestartTwiceInARowStillRestoresThePositionInOneLiveWebView()
    {
        var (engine, factory, _) = MakeEngine();
        engine.Start(new SessionIdentity.Guest());
        engine.Load(VideoId.Create("abc"), null);
        factory.Last.RaiseCommitted(engine.AwaitedNavigation);
        _ = engine.Handle(new BridgeMessage.Ready());
        engine.Commit(MakeSong());
        _ = engine.Handle(new BridgeMessage.Playback(IsPaused: false, Elapsed: 42));
        factory.Last.RaiseCrashed();

        engine.Restart();
        engine.Restart();
        factory.Last.RaiseCommitted(engine.AwaitedNavigation);
        _ = engine.Handle(new BridgeMessage.Ready());
        engine.Commit(MakeSong());

        Assert.All(factory.Created.SkipLast(1), view => Assert.True(view.Disposed));
        Assert.False(factory.Last.Disposed);
        Assert.Contains(("seekTo", "[42]"), factory.Last.Calls);
        Assert.Contains(("play", "[]"), factory.Last.Calls);
        engine.Stop();
    }

    [Fact]
    public void PausePressedDuringTheOutageKeepsTheTrackPausedAfterRestart()
    {
        var (engine, factory, _) = MakeEngine();
        engine.Start(new SessionIdentity.Guest());
        engine.Load(VideoId.Create("abc"), null);
        factory.Last.RaiseCommitted(engine.AwaitedNavigation);
        _ = engine.Handle(new BridgeMessage.Ready());
        engine.Commit(MakeSong());
        _ = engine.Handle(new BridgeMessage.Playback(IsPaused: false, Elapsed: 42));
        factory.Last.RaiseCrashed();
        engine.Send(new PlayerCommand.Pause());

        engine.Restart();
        factory.Last.RaiseCommitted(engine.AwaitedNavigation);
        _ = engine.Handle(new BridgeMessage.Ready());
        engine.Commit(MakeSong());

        Assert.Contains(("seekTo", "[42]"), factory.Last.Calls);
        Assert.DoesNotContain(factory.Last.Calls, call => call.Action == "play");
        engine.Stop();
    }

    [Fact]
    public void RestartWithoutAStartedPlayerCreatesNothing()
    {
        var (engine, factory, _) = MakeEngine();
        engine.Restart();
        Assert.Empty(factory.Created);

        engine.Start(new SessionIdentity.Guest());
        engine.Stop();
        engine.Restart();

        Assert.Single(factory.Created);
    }
}

internal static class RecoveryTestExtensions
{
    internal static Uri? NextRecoveryURL_Helper(this PlayerEngine engine) => engine.NextRecoveryUrl();
}

public class OutageRecoveryTests
{
    private static SongInfo MakeSong() =>
        new(
            VideoId: VideoId.Create("abc"),
            Title: "T",
            Artist: "A",
            Duration: 100,
            Url: new Uri("https://music.youtube.com/watch?v=abc"));

    [Fact]
    public void RecoveryRestartsAfterTheEngineGaveUp()
    {
        PlayerEngine engine = new(new FakePlayerWebViewFactory(), _ => Task.FromResult(true));
        engine.Commit(MakeSong());
        for (int i = 0; i < PlayerRules.MaxReloadAttempts; i++)
        {
            _ = engine.NextRecoveryUrl();
        }

        Assert.Null(engine.NextRecoveryUrl());
        engine.PrepareRecovery();
        Assert.Equal("https://music.youtube.com/watch?v=abc", engine.NextRecoveryUrl()?.AbsoluteUri);
    }

    [Fact]
    public void RecoveryKeepsAPendingSnapshot()
    {
        PlayerEngine engine = new(new FakePlayerWebViewFactory(), _ => Task.FromResult(true));
        engine.Commit(MakeSong());
        engine.ResumeAt = 42;
        engine.PrepareRecovery();
        Assert.Equal(42, engine.ResumeAt);
    }

    [Fact]
    public void RecoveryWithoutATargetDoesNothing()
    {
        PlayerEngine engine = new(new FakePlayerWebViewFactory(), _ => Task.FromResult(true));
        engine.Send(new PlayerCommand.Recover());
        Assert.Equal(0, engine.Attempts);
        Assert.Null(engine.NextRecoveryUrl());
    }
}
