using RutaWave.Music.Playback;
using Xunit;
using static RutaWave.Presentation.Tests.NowPlaying.Harness;

namespace RutaWave.Presentation.Tests.NowPlaying;

public sealed class NetworkRecoveryTests
{
    private static Harness Playing(bool paused = false)
    {
        Harness h = new();
        h.Player.Song = Song("a");
        h.Player.IsPaused = paused;
        return h;
    }

    private static void Outage(Harness h)
    {
        h.Model.NetworkChanged(isOnline: false);
        h.Model.NetworkChanged(isOnline: true);
    }

    [Fact]
    public void PlaybackResumesOnceAfterAnOutage()
    {
        using Harness h = Playing();
        Outage(h);
        h.Model.NetworkChanged(isOnline: true);
        Assert.Equal([new PlayerCommand.Recover()], h.Player.Sent);
    }

    [Fact]
    public void APausedPlayerStaysPaused()
    {
        using Harness h = Playing(paused: true);
        Outage(h);
        Assert.Empty(h.Player.Sent);
    }

    [Fact]
    public void NothingLoadedMeansNothingToRecover()
    {
        using Harness h = new();
        Outage(h);
        Assert.Empty(h.Player.Sent);
    }

    [Fact]
    public void ASecondOutageRecoversAgain()
    {
        using Harness h = Playing();
        Outage(h);
        h.Clock.Advance(TimeSpan.FromSeconds(31));
        Outage(h);
        Assert.Equal([new PlayerCommand.Recover(), new PlayerCommand.Recover()], h.Player.Sent);
    }

    [Fact]
    public void ReconnectsWithinThirtySecondsRecoverOnce()
    {
        using Harness h = Playing();
        Outage(h);
        h.Clock.Advance(TimeSpan.FromSeconds(5));
        Outage(h);
        Assert.Equal([new PlayerCommand.Recover()], h.Player.Sent);
    }

    [Fact]
    public void PausingDuringTheOutageSendsNothing()
    {
        using Harness h = Playing();
        h.Model.NetworkChanged(isOnline: false);
        h.Player.IsPaused = true;
        h.Model.NetworkChanged(isOnline: true);
        Assert.Empty(h.Player.Sent);
    }

    [Fact]
    public void AnAccountSwitchDuringTheOutageSendsNothing()
    {
        using Harness h = Playing();
        h.Model.NetworkChanged(isOnline: false);
        h.Model.ResetAccountState();
        h.Model.NetworkChanged(isOnline: true);
        Assert.Empty(h.Player.Sent);
    }

    [Fact]
    public void GoingOnlineWithoutAnOutageSendsNothing()
    {
        using Harness h = Playing();
        h.Model.NetworkChanged(isOnline: true);
        Assert.Empty(h.Player.Sent);
    }
}
