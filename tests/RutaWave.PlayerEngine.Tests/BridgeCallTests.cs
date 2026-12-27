using RutaWave.Music.Playback;
using RutaWave.Music.SharedKernel;
using Xunit;

namespace RutaWave.PlayerEngine.Tests;

public class BridgeCallTests
{
    private static QueueEntry Item(string id, bool current = false, string? setId = null) =>
        new(VideoId.Create(id), "T", "A", null, 1, current, setId);

    private static IReadOnlyList<QueueEntry> SampleQueue =>
    [
        Item("aaa", current: true, setId: "S1"),
        Item("bbb"),
        Item("ccc", setId: "S3"),
    ];

    [Fact]
    public void VolumeIsClampedAndScaled()
    {
        Assert.Equal("[50]", PlayerRules.BridgeCall(new PlayerCommand.SetVolume(0.5), [])?.ArgsJson);
        Assert.Equal("[100]", PlayerRules.BridgeCall(new PlayerCommand.SetVolume(7), [])?.ArgsJson);
        Assert.Equal("[0]", PlayerRules.BridgeCall(new PlayerCommand.SetVolume(-3), [])?.ArgsJson);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void NonFiniteVolumeIsRefused(double volume)
    {
        Assert.Null(PlayerRules.BridgeCall(new PlayerCommand.SetVolume(volume), []));
    }

    [Fact]
    public void SeekArguments()
    {
        var to = PlayerRules.BridgeCall(new PlayerCommand.Seek(30), []);
        Assert.NotNull(to);
        Assert.Equal("seekTo", to.Value.Action);
        Assert.Equal("[30]", to.Value.ArgsJson);

        var by = PlayerRules.BridgeCall(new PlayerCommand.Skip(-10), []);
        Assert.NotNull(by);
        Assert.Equal("seekBy", by.Value.Action);
        Assert.Equal("[-10]", by.Value.ArgsJson);

        Assert.Null(PlayerRules.BridgeCall(new PlayerCommand.Seek(-1), []));
        Assert.Null(PlayerRules.BridgeCall(new PlayerCommand.Skip(double.NaN), []));
    }

    [Fact]
    public void PlainCommandsMapToNamedActions()
    {
        (PlayerCommand Command, string Action)[] expected =
        [
            (new PlayerCommand.Play(), "play"),
            (new PlayerCommand.Pause(), "pause"),
            (new PlayerCommand.Next(), "next"),
            (new PlayerCommand.Previous(), "previous"),
            (new PlayerCommand.ToggleMute(), "toggleMute"),
            (new PlayerCommand.Mute(), "mute"),
            (new PlayerCommand.Unmute(), "unmute"),
            (new PlayerCommand.ToggleShuffle(), "toggleShuffle"),
            (new PlayerCommand.CycleRepeat(), "cycleRepeat"),
        ];

        foreach ((PlayerCommand command, string action) in expected)
        {
            Assert.Equal(action, PlayerRules.BridgeCall(command, [])?.Action);
        }
    }

    [Fact]
    public void ToggleFollowsTheShownState()
    {
        Assert.Equal(new PlayerCommand.Play(), PlayerRules.PageCommand(new PlayerCommand.TogglePlay(), isPaused: true));
        Assert.Equal(new PlayerCommand.Pause(), PlayerRules.PageCommand(new PlayerCommand.TogglePlay(), isPaused: false));
        Assert.Equal(new PlayerCommand.Next(), PlayerRules.PageCommand(new PlayerCommand.Next(), isPaused: true));
        Assert.Equal(new PlayerCommand.Seek(5), PlayerRules.PageCommand(new PlayerCommand.Seek(5), isPaused: false));
    }

    [Fact]
    public void HostOnlyCommandsAreNotPageCalls()
    {
        Assert.Null(PlayerRules.BridgeCall(new PlayerCommand.TogglePlay(), []));
        Assert.Null(PlayerRules.BridgeCall(new PlayerCommand.SetLike(LikeStatus.Like), []));
        Assert.Null(PlayerRules.BridgeCall(new PlayerCommand.Load(VideoId.Create("abc"), null), []));
        Assert.Null(PlayerRules.BridgeCall(new PlayerCommand.Resume(VideoId.Create("abc"), null, 30), []));
    }

    [Fact]
    public void QueueOperationsCarryRowIdentity()
    {
        var jump = PlayerRules.BridgeCall(new PlayerCommand.PlayQueueItem(2), SampleQueue);
        Assert.NotNull(jump);
        Assert.Equal("jump", jump.Value.Action);
        Assert.Equal("""[2,"ccc","S3"]""", jump.Value.ArgsJson);

        var remove = PlayerRules.BridgeCall(new PlayerCommand.RemoveQueueItem(1), SampleQueue);
        Assert.NotNull(remove);
        Assert.Equal("""[1,"bbb",null]""", remove.Value.ArgsJson);

        var move = PlayerRules.BridgeCall(new PlayerCommand.MoveQueueItem(2, 0), SampleQueue);
        Assert.NotNull(move);
        Assert.Equal("move", move.Value.Action);
        Assert.Equal("""[2,"ccc","S3",0]""", move.Value.ArgsJson);
    }

    [Fact]
    public void QueueWindowOffsetAddressesPageRows()
    {
        var jump = PlayerRules.BridgeCall(new PlayerCommand.PlayQueueItem(2), SampleQueue, offset: 600);
        Assert.Equal("""[602,"ccc","S3"]""", jump?.ArgsJson);

        var move = PlayerRules.BridgeCall(new PlayerCommand.MoveQueueItem(2, 1), SampleQueue, offset: 600);
        Assert.Equal("""[602,"ccc","S3",601]""", move?.ArgsJson);
    }

    [Fact]
    public void UpcomingRowsFollowTheCurrentOne()
    {
        Assert.Equal([VideoId.Create("bbb"), VideoId.Create("ccc")], PlayerRules.UpcomingVideoIds(SampleQueue));
        Assert.Empty(PlayerRules.UpcomingVideoIds([]));
    }

    [Fact]
    public void StaleOrCurrentQueueIndexIsRefused()
    {
        Assert.Null(PlayerRules.BridgeCall(new PlayerCommand.PlayQueueItem(3), SampleQueue));
        Assert.Null(PlayerRules.BridgeCall(new PlayerCommand.PlayQueueItem(-1), SampleQueue));
        Assert.Null(PlayerRules.BridgeCall(new PlayerCommand.RemoveQueueItem(0), SampleQueue));
        Assert.Null(PlayerRules.BridgeCall(new PlayerCommand.RemoveQueueItem(9), SampleQueue));
        Assert.Null(PlayerRules.BridgeCall(new PlayerCommand.MoveQueueItem(0, 3), SampleQueue));
    }

    [Fact]
    public void EnqueueSendsRawIdsWithinTheBatchLimit()
    {
        var call = PlayerRules.BridgeCall(
            new PlayerCommand.Enqueue(new EquatableList<VideoId>([VideoId.Create("abc"), VideoId.Create("def")]), PlayNext: true),
            []);
        Assert.Equal("""[["abc","def"],true]""", call?.ArgsJson);

        Assert.Null(PlayerRules.BridgeCall(new PlayerCommand.Enqueue(new EquatableList<VideoId>([]), PlayNext: false), []));

        VideoId[] tooMany = Enumerable.Range(0, PlayerRules.MaxRestoredQueueItems + 1)
            .Select(i => VideoId.Create($"id{i}"))
            .ToArray();
        Assert.Null(PlayerRules.BridgeCall(new PlayerCommand.Enqueue(new EquatableList<VideoId>(tooMany), PlayNext: false), []));
    }

    [Fact]
    public void AdRefusesNextAndSeeksOnly()
    {
        Assert.True(PlayerRules.IsRefusedDuringAd(new PlayerCommand.Next()));
        Assert.True(PlayerRules.IsRefusedDuringAd(new PlayerCommand.Seek(1)));
        Assert.True(PlayerRules.IsRefusedDuringAd(new PlayerCommand.Skip(1)));
        Assert.False(PlayerRules.IsRefusedDuringAd(new PlayerCommand.Pause()));
        Assert.False(PlayerRules.IsRefusedDuringAd(new PlayerCommand.SetVolume(0.5)));
    }

    [Theory]
    [InlineData("3:32", 212.0)]
    [InlineData("0:05", 5.0)]
    [InlineData("1:02:03", 3723.0)]
    public void ParsesDurations(string text, double seconds)
    {
        Assert.Equal(seconds, PlayerRules.ParseDuration(text));
    }

    [Theory]
    [InlineData("")]
    [InlineData("5")]
    [InlineData("a:bc")]
    [InlineData("1:-2")]
    [InlineData("1:2:3:4")]
    [InlineData(":30")]
    [InlineData("1:")]
    public void RejectsBadDurations(string text)
    {
        Assert.Null(PlayerRules.ParseDuration(text));
    }
}
