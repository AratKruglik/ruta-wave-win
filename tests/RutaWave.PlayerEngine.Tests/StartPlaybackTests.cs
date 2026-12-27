using RutaWave.Music.Playback;
using RutaWave.Music.SharedKernel;
using Xunit;

namespace RutaWave.PlayerEngine.Tests;

public class StartPlaybackTests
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
    public void LoadWithoutAPlayerSetsNoIntent()
    {
        PlayerEngine engine = MakeEngine();
        engine.Load(VideoId.Create("abc"), null);
        Assert.False(engine.StartsPlayback);
    }

    [Fact]
    public void PagePlayingEndsTheIntent()
    {
        PlayerEngine engine = MakeEngine();
        engine.StartsPlayback = true;
        _ = engine.Handle(new BridgeMessage.Playback(true, 0));
        Assert.True(engine.StartsPlayback);
        _ = engine.Handle(new BridgeMessage.Playback(false, 1));
        Assert.False(engine.StartsPlayback);
    }

    [Fact]
    public void PauseEndsTheIntent()
    {
        PlayerEngine engine = MakeEngine();
        engine.StartsPlayback = true;
        engine.Send(new PlayerCommand.Pause());
        Assert.False(engine.StartsPlayback);
    }

    [Fact]
    public void ToggleThatResolvesToPauseEndsTheIntent()
    {
        PlayerEngine engine = MakeEngine();
        _ = engine.Handle(new BridgeMessage.Playback(false, 1));
        engine.StartsPlayback = true;
        engine.Send(new PlayerCommand.TogglePlay());
        Assert.False(engine.StartsPlayback);
    }

    [Fact]
    public void OtherCommandsKeepTheIntent()
    {
        PlayerCommand[] commands =
        [
            new PlayerCommand.Seek(10),
            new PlayerCommand.SetVolume(0.5),
            new PlayerCommand.ToggleMute(),
            new PlayerCommand.Play(),
        ];

        foreach (PlayerCommand command in commands)
        {
            PlayerEngine engine = MakeEngine();
            engine.StartsPlayback = true;
            engine.Send(command);
            Assert.True(engine.StartsPlayback);
        }
    }

    [Fact]
    public void StopEndsTheIntent()
    {
        PlayerEngine engine = MakeEngine();
        engine.StartsPlayback = true;
        engine.Stop();
        Assert.False(engine.StartsPlayback);
    }

    [Fact]
    public void UnavailableEndsTheIntent()
    {
        PlayerEngine engine = MakeEngine();
        engine.StartsPlayback = true;
        _ = engine.Handle(new BridgeMessage.Unavailable(VideoId.Create("abc")));
        Assert.False(engine.StartsPlayback);
    }

    [Fact]
    public void SnapshotKeepsTheIntentOfAPlayingPlayer()
    {
        PlayerEngine engine = MakeEngine();
        _ = engine.Handle(new BridgeMessage.Playback(false, 5));
        engine.SnapshotForRestore();
        Assert.True(engine.StartsPlayback);
    }

    [Fact]
    public void SnapshotOfAPausedPlayerSetsNoIntent()
    {
        PlayerEngine engine = MakeEngine();
        engine.StartsPlayback = true;
        _ = engine.Handle(new BridgeMessage.Playback(true, 5));
        engine.ResumeAt = null;
        engine.SnapshotForRestore();
        Assert.False(engine.StartsPlayback);
    }

    [Fact]
    public void SecondSnapshotKeepsTheFirstIntent()
    {
        PlayerEngine engine = MakeEngine();
        _ = engine.Handle(new BridgeMessage.Playback(false, 5));
        engine.SnapshotForRestore();
        _ = engine.Handle(new BridgeMessage.Playback(true, 5));
        engine.SnapshotForRestore();
        Assert.True(engine.StartsPlayback);
    }

    [Fact]
    public void SongReportsKeepTheIntentUntilThePagePlays()
    {
        PlayerEngine engine = MakeEngine();
        engine.Target = (VideoId.Create("abc"), null);
        engine.StartsPlayback = true;
        _ = engine.Handle(new BridgeMessage.Song(MakeSong("abc"), null));
        _ = engine.Handle(new BridgeMessage.Song(MakeSong("other"), null));
        Assert.True(engine.StartsPlayback);
    }
}
