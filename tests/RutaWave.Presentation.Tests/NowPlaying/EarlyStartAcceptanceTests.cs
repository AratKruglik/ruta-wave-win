using RutaWave.Music.Catalog;
using RutaWave.Music.Playback;
using RutaWave.Music.SharedKernel;
using Xunit;
using static RutaWave.Presentation.Tests.NowPlaying.Harness;

namespace RutaWave.Presentation.Tests.NowPlaying;

/// <summary>A command given before the player is ready.</summary>
public sealed class EarlyStartAcceptanceTests
{
    private static readonly LastPlayback Saved = new(Id("last"), List("PL0"), 42);
    private static readonly PlayerCommand Restore = new PlayerCommand.Resume(Id("last"), List("PL0"), 42);
    private static readonly PlayerCommand LoadA = Load("a", "PL1");
    private static readonly MusicItem A = Item(Track("a", "PL1"));

    /// <summary>A player that has not loaded its page yet.</summary>
    private static Harness Unready(
        LastPlayback? saved = null,
        int pendingMilliseconds = 20_000,
        Func<WatchTarget, Task<IReadOnlyList<VideoId>>>? resolve = null)
    {
        Harness h = new(resolveAll: resolve, pendingTimeout: TimeSpan.FromMilliseconds(pendingMilliseconds));
        h.Player.IsReady = false;
        h.Player.IsPaused = true;
        h.Preferences.LastPlayback = saved;
        return h;
    }

    public enum EarlyEntryPoint
    {
        Row,
        HeaderButton,
        StartRadio,
    }

    [Fact]
    public void Ac1_ATrackPlayedBeforeThePlayerStartsIsLoadedOnceAfterTheStart()
    {
        using Harness h = Unready();
        h.Model.Play(A);
        Assert.Empty(h.Player.Sent);
        h.Model.ResumeLastSession();
        Assert.Equal([LoadA], h.Player.Loads);
    }

    [Fact]
    public void Ac2_ATrackPickedDuringTheStartIsNotReplacedByTheLastSession()
    {
        using Harness h = Unready(Saved);
        h.Model.Play(A);
        h.Model.ResumeLastSession();
        Assert.Equal([LoadA], h.Player.Starts);
    }

    [Theory]
    [InlineData(EarlyEntryPoint.Row)]
    [InlineData(EarlyEntryPoint.HeaderButton)]
    [InlineData(EarlyEntryPoint.StartRadio)]
    public void Ac3_EveryWayOfPickingStartsTheItemAfterTheStart(EarlyEntryPoint entry)
    {
        using Harness h = Unready(Saved);
        PlayerCommand expected = LoadA;
        switch (entry)
        {
            case EarlyEntryPoint.Row:
                h.Model.Play(A);
                break;
            case EarlyEntryPoint.HeaderButton:
                h.Model.Play(new WatchTarget(Id("a"), List("PL1")));
                break;
            case EarlyEntryPoint.StartRadio:
                h.Model.StartRadio(Track("a"));
                expected = Load("a", "RDAMVMa");
                break;
        }

        Assert.Empty(h.Player.Sent);
        h.Model.ResumeLastSession();
        Assert.Equal([expected], h.Player.Starts);
    }

    [Fact]
    public void Ac4_PlayBeforeTheStartPlaysTheLastTrackFromItsSavedPosition()
    {
        using Harness h = Unready(Saved);
        h.Model.TogglePlay();
        h.Model.ResumeLastSession();
        Assert.Equal([Restore, new PlayerCommand.Play()], h.Player.Sent);
    }

    [Fact]
    public void Ac5_PlayWhileTheLastTrackLoadsKeepsTheSavedPosition()
    {
        using Harness h = Unready(Saved).Start();
        h.Model.ResumeLastSession();
        h.Model.TogglePlay();
        h.Player.Report(Song("last", duration: 200));
        h.Emit(new PlaybackEvent.PlaybackChanged(IsPaused: true, Elapsed: 0));
        Assert.Equal(42, h.Preferences.LastPlayback?.Elapsed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Ac6_PlayWithNothingToRestoreLoadsNothingAndSaysNothing(bool restoringSwitchedOff)
    {
        using Harness h = Unready(restoringSwitchedOff ? Saved : null);
        h.Preferences.ResumeOnStart = !restoringSwitchedOff;
        h.Model.TogglePlay();
        h.Model.ResumeLastSession();
        Assert.Empty(h.Player.Loads);
        Assert.DoesNotContain(Restore, h.Player.Sent);
        Assert.Null(h.Toasts.Message);
    }

    [Fact]
    public void Ac7_WithNoCommandTheLastTrackIsRestoredPaused()
    {
        using Harness h = Unready(Saved);
        h.Model.ResumeLastSession();
        Assert.Equal([Restore], h.Player.Sent);
    }

    [Fact]
    public void Ac8_OfTwoEarlyPicksOnlyTheLastIsLoaded()
    {
        using Harness h = Unready();
        h.Model.Play(A);
        h.Model.Play(Item(Track("b", "PL1")));
        h.Model.ResumeLastSession();
        Assert.Equal([Load("b", "PL1")], h.Player.Loads);
    }

    [Fact]
    public void Ac9_AnAlbumThatAnswersLateDoesNotReplaceTheTrackClickedAfterIt()
    {
        TaskCompletionSource<IReadOnlyList<VideoId>> answer = new();
        using Harness h = Unready(resolve: _ => answer.Task);
        h.Model.Play(Album(new WatchTarget(PlaylistId: List("OLAK1"))));
        h.Settle();
        h.Model.Play(A);
        answer.SetResult([Id("album")]);
        h.Settle();
        h.Model.ResumeLastSession();
        h.Settle();
        Assert.Equal([LoadA], h.Player.Loads);
    }

    [Fact]
    public void Ac10_PausingBeforeReadinessCancelsTheWaitingStart()
    {
        using Harness h = Unready();
        h.Model.Play(A);
        h.Model.TogglePlay();
        h.Model.ResumeLastSession();
        Assert.Empty(h.Player.Starts);
        Assert.Null(h.Model.PendingItem);
    }

    [Fact]
    public void Ac10_PausingAfterAnEarlyPlayRestoresTheLastTrackPaused()
    {
        using Harness h = Unready(Saved);
        h.Model.TogglePlay();
        h.Model.TogglePlay();
        h.Model.ResumeLastSession();
        Assert.Equal([Restore], h.Player.Sent);
    }

    [Fact]
    public void Ac11_NextAndPreviousBeforeReadinessLeaveTheRememberedPlayAlone()
    {
        using Harness h = Unready(Saved);
        h.Model.TogglePlay();
        h.Model.Next();
        h.Model.Previous();
        h.Model.ResumeLastSession();
        Assert.Equal([Restore, new PlayerCommand.Play()], h.Player.Sent);
    }

    public static TheoryData<PlaybackEvent> FirstStartEvents =>
    [
        new PlaybackEvent.Stopped(),
        new PlaybackEvent.Error(new PlayerError.PageLoadFailed()),
        new PlaybackEvent.Error(new PlayerError.PlayerTimeout()),
    ];

    [Theory]
    [MemberData(nameof(FirstStartEvents))]
    public void Ac12_ThePendingStateSurvivesTheFirstStartAndRetriedLoads(PlaybackEvent playbackEvent)
    {
        using Harness h = Unready().Start();
        h.Model.Play(A);
        h.Emit(playbackEvent);
        Assert.Equal(A, h.Model.PendingItem);
    }

    [Fact]
    public void Ac13_WhenTheLimitPassesTheSpinnerClearsAndAMessageAppears()
    {
        using Harness h = Unready(pendingMilliseconds: 50);
        h.Model.Play(A);
        Assert.True(h.Eventually(() => h.Toasts.Message is not null));
        Assert.Null(h.Model.PendingItem);
    }

    [Fact]
    public void Ac14_AfterTheMessageALateStartPlaysNothing()
    {
        using Harness h = Unready(pendingMilliseconds: 50).Start();
        h.Model.Play(A);
        Assert.True(h.Eventually(() => h.Model.PendingItem is null));
        h.Model.ResumeLastSession();
        h.Player.IsReady = true;
        h.Emit(new PlaybackEvent.Ready());
        Assert.Empty(h.Player.Starts);
    }

    [Fact]
    public void Ac14_ALoadAlreadySentIsPausedWhenTheLimitPasses()
    {
        using Harness h = Unready(pendingMilliseconds: 50);
        h.Model.ResumeLastSession();
        h.Model.Play(A);
        Assert.True(h.Eventually(() => h.Model.PendingItem is null));
        Assert.Equal([LoadA, new PlayerCommand.Pause()], h.Player.Sent);
    }

    /// <summary>Media keys reach the model as <c>Perform</c>.</summary>
    [Fact]
    public void Ac15_AMediaKeyPauseCancelsTheStartThatIsWaiting()
    {
        using Harness h = Unready();
        h.Player.IsReady = true;
        h.Player.Song = Song("old");
        h.Player.IsPaused = false;
        h.Model.Play(A);
        h.Model.Perform(new PlayerCommand.Pause());
        Assert.Equal(new PlayerCommand.Pause(), h.Player.Last);
        Assert.Null(h.Model.PendingItem);
    }
}
