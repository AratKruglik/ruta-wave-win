using RutaWave.Music.Playback;
using RutaWave.Music.SharedKernel;
using Xunit;

namespace RutaWave.PlayerEngine.Tests;

public class ResumeTests
{
    private static SongInfo MakeSong(string id = "abc") =>
        new(
            VideoId: VideoId.Create(id),
            Title: "T",
            Artist: "A",
            Duration: 100,
            Url: new Uri($"https://music.youtube.com/watch?v={id}"),
            IsPaused: true,
            PlaylistId: PlaylistId.Create("PL1"));

    private static PlayerEngine MakeEngine() => new(new FakePlayerWebViewFactory(), _ => Task.FromResult(true));

    [Fact]
    public void ResumeWithoutAPlayerDoesNothing()
    {
        PlayerEngine engine = MakeEngine();
        engine.Resume(VideoId.Create("abc"), null, 42);
        Assert.Null(engine.Target);
        Assert.Null(engine.ResumeAt);
        Assert.False(engine.HoldsPause);
    }

    [Fact]
    public void HoldEndsOnceTheResumedTrackIsPausedAtItsPosition()
    {
        PlayerEngine engine = MakeEngine();
        engine.Target = (VideoId.Create("abc"), null);
        engine.ResumeAt = 42;
        engine.HoldsPause = true;
        _ = engine.Handle(new BridgeMessage.Playback(true, 0));
        Assert.True(engine.HoldsPause);
        engine.Commit(MakeSong());
        Assert.Null(engine.ResumeAt);
        _ = engine.Handle(new BridgeMessage.Playback(true, 42));
        Assert.False(engine.HoldsPause);
    }

    [Fact]
    public void PlaybackStartedDuringTheHoldKeepsIt()
    {
        PlayerEngine engine = MakeEngine();
        engine.Target = (VideoId.Create("abc"), null);
        engine.HoldsPause = true;
        engine.Commit(MakeSong());
        _ = engine.Handle(new BridgeMessage.Playback(false, 0));
        Assert.True(engine.HoldsPause);
    }

    [Fact]
    public void UserPlaybackCommandsEndTheHold()
    {
        PlayerCommand[] commands =
        [
            new PlayerCommand.Play(),
            new PlayerCommand.TogglePlay(),
            new PlayerCommand.Next(),
            new PlayerCommand.Previous(),
            new PlayerCommand.PlayQueueItem(0),
        ];

        foreach (PlayerCommand command in commands)
        {
            PlayerEngine engine = MakeEngine();
            engine.HoldsPause = true;
            engine.Send(command);
            Assert.False(engine.HoldsPause);
        }
    }

    [Fact]
    public void OtherCommandsKeepTheHold()
    {
        PlayerCommand[] commands =
        [
            new PlayerCommand.Seek(10),
            new PlayerCommand.SetVolume(0.5),
            new PlayerCommand.ToggleMute(),
        ];

        foreach (PlayerCommand command in commands)
        {
            PlayerEngine engine = MakeEngine();
            engine.HoldsPause = true;
            engine.Send(command);
            Assert.True(engine.HoldsPause);
        }
    }

    [Fact]
    public void StopEndsTheHold()
    {
        PlayerEngine engine = MakeEngine();
        engine.HoldsPause = true;
        engine.Stop();
        Assert.False(engine.HoldsPause);
    }

    [Fact]
    public void ResumeHasNoBridgeCall()
    {
        Assert.Null(PlayerRules.BridgeCall(new PlayerCommand.Resume(VideoId.Create("abc"), null, 1), []));
    }
}
