using RutaWave.Music.Catalog;
using RutaWave.Music.Playback;
using Xunit;
using static RutaWave.Presentation.Tests.NowPlaying.Harness;

namespace RutaWave.Presentation.Tests.NowPlaying;

/// <summary>What the bar does with a start that a call holds.</summary>
public sealed class CallDuringLoadAcceptanceTests
{
    private static readonly MusicItem A = Item(Track("a", "PL1"));

    private static Harness Called(int pendingMilliseconds = 20_000, SongInfo? playing = null)
    {
        Harness h = new(pendingTimeout: TimeSpan.FromMilliseconds(pendingMilliseconds));
        h.Player.IsPaused = true;
        h.Player.Song = playing;
        h.Model.Play(A);
        h.Call(true);
        return h;
    }

    private static IEnumerable<PlayerCommand> StartsSince(Harness h, int mark) => h.Player.Sent.Skip(mark)
        .Where(c => c is PlayerCommand.Load or PlayerCommand.Resume or PlayerCommand.Play or PlayerCommand.TogglePlay);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Ac9_PlayInTheBarOrOnAMediaKeyStartsTheHeldTrack(bool toggles)
    {
        using Harness h = Called(playing: Song("old", duration: 200));
        int mark = h.Player.Sent.Count;
        h.Model.Perform(toggles ? new PlayerCommand.TogglePlay() : new PlayerCommand.Play());
        Assert.Equal([new PlayerCommand.Play()], StartsSince(h, mark));
        h.Player.IsPaused = false;
        h.Model.Playback.Handle(new PlaybackEvent.PlaybackChanged(IsPaused: false, Elapsed: 1));
        // The call does not pause it again.
        Assert.Equal(new PlayerCommand.Play(), h.Player.Last);
    }

    [Fact]
    public void Ac11_TheHeldTrackKeepsItsTitleAndItsRowStopsSpinning()
    {
        using Harness h = Called();
        Assert.Equal(A, h.Model.PendingItem);
        Assert.False(h.Model.IsPending(A));
    }

    [Fact]
    public void Ac12_ACallLongerThanTheLimitKeepsTheStartAndSaysNothing()
    {
        using Harness h = Called(pendingMilliseconds: 50);
        Assert.False(h.Eventually(() => h.Toasts.Message is not null, seconds: 0.3));
        Assert.Equal(A, h.Model.PendingItem);
        int mark = h.Player.Sent.Count;
        h.Call(false);
        Assert.Equal([new PlayerCommand.Play()], StartsSince(h, mark));
    }

    [Fact]
    public void Ac13_AfterTheCallTheSpinnerReturnsWithAFreshLimit()
    {
        using Harness h = Called(pendingMilliseconds: 100);
        Assert.False(h.Eventually(() => h.Toasts.Message is not null, seconds: 0.3));
        h.Call(false);
        Assert.True(h.Model.IsPending(A));
        Assert.True(h.Eventually(() => h.Toasts.Message is not null, seconds: 3));
        Assert.Null(h.Model.PendingItem);
    }
}
