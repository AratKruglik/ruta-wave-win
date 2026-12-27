using RutaWave.Music.Playback;
using RutaWave.Music.SharedKernel;
using Xunit;

namespace RutaWave.PlayerEngine.Tests;

public class LikeStateTests
{
    private static SongInfo MakeSong(string id) =>
        new(
            VideoId: VideoId.Create(id),
            Title: "T",
            Artist: "A",
            Duration: 100,
            Url: new Uri($"https://music.youtube.com/watch?v={id}"));

    private static PlayerEngine MakeEngine() => new(new FakePlayerWebViewFactory(), _ => Task.FromResult(true));

    [Fact]
    public void ReportForAnotherVideoDoesNotChangeTheCurrentTrack()
    {
        PlayerEngine engine = MakeEngine();
        engine.Commit(MakeSong("a"));
        Assert.Null(engine.Handle(new BridgeMessage.Like(LikeStatus.Like, VideoId.Create("b"))));
        Assert.Equal(LikeStatus.Indifferent, engine.Like);
    }

    [Fact]
    public void ReportForNextVideoIsAppliedWhenItCommits()
    {
        PlayerEngine engine = MakeEngine();
        engine.Commit(MakeSong("a"));
        _ = engine.Handle(new BridgeMessage.Like(LikeStatus.Like, VideoId.Create("b")));
        Assert.Equal(LikeStatus.Indifferent, engine.Like);
        engine.Commit(MakeSong("b"));
        Assert.Equal(LikeStatus.Like, engine.Like);
    }

    [Fact]
    public async Task LikedTrackDoesNotLeakOntoTheNextOne()
    {
        PlayerEngine engine = MakeEngine();
        engine.Commit(MakeSong("a"));
        _ = engine.Handle(new BridgeMessage.Like(LikeStatus.Like, VideoId.Create("a")));
        using CancellationTokenSource cts = new(TimeSpan.FromSeconds(2));
        await using var enumerator = engine.Events(cts.Token).GetAsyncEnumerator(cts.Token);
        engine.Commit(MakeSong("b"));
        Assert.Equal(LikeStatus.Indifferent, engine.Like);
        engine.Stop();

        List<PlaybackEvent> seen = [];
        while (await enumerator.MoveNextAsync())
        {
            if (enumerator.Current is PlaybackEvent.Stopped)
            {
                break;
            }

            seen.Add(enumerator.Current);
        }

        Assert.Equal([new PlaybackEvent.SongChanged(MakeSong("b")), new PlaybackEvent.LikeChanged(LikeStatus.Indifferent)], seen);
    }

    [Fact]
    public void StopDropsAReportForASongThatNeverCommitted()
    {
        PlayerEngine engine = MakeEngine();
        engine.Commit(MakeSong("a"));
        _ = engine.Handle(new BridgeMessage.Like(LikeStatus.Like, VideoId.Create("b")));
        engine.Stop();
        engine.Commit(MakeSong("b"));
        Assert.Equal(LikeStatus.Indifferent, engine.Like);
    }
}
