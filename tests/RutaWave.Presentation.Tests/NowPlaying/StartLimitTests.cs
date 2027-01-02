using RutaWave.Music.Catalog;
using RutaWave.Music.Playback;
using Xunit;
using static RutaWave.Presentation.Tests.NowPlaying.Harness;

namespace RutaWave.Presentation.Tests.NowPlaying;

/// <summary>What the 20 s start limit does to a start that is not stuck.</summary>
public sealed class StartLimitTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromMilliseconds(200);

    private static readonly MusicItem Clicked = Item(Track("x"));

    /// <summary>Whether the limit fired, watching well past it.</summary>
    private static bool LimitFires(Harness h) => h.Eventually(() => h.Toasts.Message is not null, seconds: 1);

    private static void Ad(Harness h, bool isAd)
    {
        h.Player.IsAd = isAd;
        h.Emit(new PlaybackEvent.AdChanged(isAd));
    }

    [Fact]
    public void APreRollAdLongerThanTheLimitIsNotAFailedStart()
    {
        using Harness h = new Harness(pendingTimeout: Limit).Start();
        h.Player.Song = Song("old");
        h.Model.Play(Clicked);
        Ad(h, true);
        h.Emit(new PlaybackEvent.PlaybackChanged(IsPaused: false, Elapsed: 0));
        Assert.False(LimitFires(h));
        Assert.Equal(0, h.Player.Count<PlayerCommand.Pause>());
    }

    [Fact]
    public void APageThatAnswersWithTheCurrentTrackDoesNotGetItPaused()
    {
        using Harness h = new Harness(pendingTimeout: Limit).Start();
        h.Player.Song = Song("y");
        h.Model.Play(Clicked);
        h.Emit(new PlaybackEvent.PlaybackChanged(IsPaused: false, Elapsed: 0));
        Assert.False(LimitFires(h));
        Assert.Equal(0, h.Player.Count<PlayerCommand.Pause>());
    }

    [Fact]
    public void APageThatAnswersWithAnotherNewTrackEndsTheWait()
    {
        using Harness h = new Harness(pendingTimeout: Limit).Start();
        h.Model.Play(Clicked);
        h.Emit(new PlaybackEvent.SongChanged(Song("other")));
        Assert.False(h.Model.IsStarting);
        Assert.False(LimitFires(h));
    }

    [Fact]
    public void ACollectionStillFetchingAtTheLimitIsDroppedAndTheCurrentTrackKeepsPlaying()
    {
        using Harness h = new Harness(resolve: _ => new TaskCompletionSource<string?>().Task, pendingTimeout: Limit).Start();
        h.Player.Song = Song("old");
        h.Model.Play(new WatchTarget(PlaylistId: List("RD1")));
        Assert.True(LimitFires(h));
        Assert.False(h.Model.IsStarting);
        Assert.Equal(0, h.Player.Count<PlayerCommand.Pause>());
    }

    [Fact]
    public void AStartHeldByACallShowsPlayAndTheSpinnerReturnsAfterIt()
    {
        using Harness h = new();
        h.Model.Play(Clicked);
        h.Call(true);
        Assert.True(h.Model.ShowsPlay);
        Assert.False(h.Model.ShowsSpinner);
        h.Call(false);
        Assert.True(h.Model.ShowsSpinner);
    }

    [Fact]
    public void APreRollAdThatOutlivesTheCallGetsTheLimitOnlyOnceItEnds()
    {
        using Harness h = new Harness(pendingTimeout: Limit).Start();
        h.Model.Play(Clicked);
        Ad(h, true);
        h.Call(true);
        h.Call(false);
        Assert.Equal(new PlayerCommand.Play(), h.Player.Last);
        Assert.False(LimitFires(h));
        Ad(h, false);
        Assert.True(LimitFires(h));
    }

    [Fact]
    public void AnAdThatEndsDuringTheCallStartsNoLimit()
    {
        using Harness h = new Harness(pendingTimeout: Limit).Start();
        h.Model.Play(Clicked);
        Ad(h, true);
        h.Call(true);
        Ad(h, false);
        Assert.False(LimitFires(h));
        Assert.True(h.Model.IsStartHeld);
    }

    [Fact]
    public void AHeldTrackConfirmedDuringTheCallGivesUpItsPendingTitleAndStaysHeld()
    {
        using Harness h = new Harness().Start();
        h.Model.Play(Clicked);
        h.Call(true);
        h.Player.IsPaused = true;
        h.Player.Report(Song("x"));
        h.Settle();
        Assert.False(h.Model.IsStarting);
        Assert.Null(h.Model.PendingItem);
        Assert.True(h.Model.IsStartHeld);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PausingOrSwitchingTheFeatureOffDropsAHeldStart(bool featureOff)
    {
        using Harness h = new();
        h.Model.Play(Clicked);
        h.Call(true);
        if (featureOff)
        {
            h.Preferences.PauseDuringCalls = false;
            h.Model.Playback.CancelCallResume();
        }
        else
        {
            h.Model.Perform(new PlayerCommand.Pause());
        }

        Assert.False(h.Model.IsStarting);
        Assert.False(h.Model.IsStartHeld);
        h.Call(false);
        Assert.Equal(0, h.Player.Count<PlayerCommand.Play>());
    }

    [Fact]
    public void AnAccountChangeClearsAHeldStartFromTheBar()
    {
        using Harness h = new();
        h.Model.Play(Clicked);
        h.Call(true);
        h.Model.ResetAccountState();
        Assert.False(h.Model.IsStartHeld);
        Assert.False(h.Model.IsStarting);
        Assert.Null(h.Model.PendingItem);
        h.Call(false);
        Assert.Equal(0, h.Player.Count<PlayerCommand.Play>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CancellingAHeldStartStartsNothingAfterTheCall(bool confirmed)
    {
        using Harness h = new Harness().Start();
        h.Model.Play(Clicked);
        h.Call(true);
        if (confirmed)
        {
            h.Player.Report(Song("x"));
            h.Settle();
        }

        Assert.True(h.Model.IsStartHeld);
        h.Model.Perform(new PlayerCommand.Pause());
        Assert.False(h.Model.IsStartHeld);
        Assert.False(h.Model.IsStarting);
        h.Call(false);
        Assert.Equal(0, h.Player.Count<PlayerCommand.Play>());
    }

    [Fact]
    public void AMediaKeyPlayWhileStartingNeitherCancelsNorRepeatsTheStart()
    {
        using Harness h = new();
        h.Model.Play(Clicked);
        h.Model.Perform(new PlayerCommand.Play());
        Assert.True(h.Model.IsStarting);
        Assert.Equal(Load("x", "RDAMVMx"), h.Player.Last);
    }

    [Fact]
    public void PlayAfterATimeoutWaitsAndCanTimeOutAgain()
    {
        using Harness h = new(pendingTimeout: Limit);
        h.Model.ResumeLastSession();
        h.Player.IsReady = false;
        h.Model.Play(Clicked);
        Assert.True(LimitFires(h));
        h.Model.TogglePlay();
        Assert.True(h.Model.IsStarting);
        Assert.True(h.Eventually(() => !h.Model.IsStarting));
        Assert.Equal(2, h.Player.Count<PlayerCommand.Pause>());
    }

    [Fact]
    public void TheLimitStillAppliesOnceTheAdIsOver()
    {
        using Harness h = new Harness(pendingTimeout: Limit).Start();
        h.Model.Play(Clicked);
        Ad(h, true);
        Assert.False(LimitFires(h));
        Ad(h, false);
        Assert.True(LimitFires(h));
        Assert.False(h.Model.IsStarting);
    }

    [Fact]
    public void TheLimitStartsOverWhenACollectionFetchBecomesALoad()
    {
        TaskCompletionSource<string?> answer = new();
        using Harness h = new Harness(resolve: _ => answer.Task, pendingTimeout: TimeSpan.FromSeconds(1)).Start();
        h.Model.Play(new WatchTarget(PlaylistId: List("RD1")));
        h.Settle();
        h.Clock.Advance(TimeSpan.FromMilliseconds(600));
        answer.SetResult("x");
        h.Settle();
        h.Clock.Advance(TimeSpan.FromMilliseconds(700));
        h.Settle();
        Assert.Null(h.Toasts.Message);
        Assert.True(h.Eventually(() => h.Toasts.Message is not null));
    }

    [Fact]
    public void AFetchThatFailsEndsTheWaitWithOneMessage()
    {
        using Harness h = new(resolve: _ => Task.FromResult<string?>(null));
        h.Model.Play(new WatchTarget(PlaylistId: List("RD1")));
        h.Settle();
        Assert.False(h.Model.IsStarting);
        Assert.Equal("Couldn't play this", h.Toasts.Message);
    }
}
