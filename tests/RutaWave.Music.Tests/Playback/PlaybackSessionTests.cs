using RutaWave.Music.Playback;
using RutaWave.Music.SharedKernel;
using Xunit;

namespace RutaWave.Music.Tests.Playback;

public sealed class PlaybackSessionTests
{
    private static QueueEntry Entry(string id, bool current = false) =>
        new(VideoId.Create(id), "T", "A", null, 1, current);

    private static readonly QueueEntry[] Queue = [Entry("a"), Entry("b", current: true), Entry("c"), Entry("d")];
    private readonly PlaybackSession _session = new(Queue, canEdit: true);

    [Fact]
    public void ThePlayingRowIsNeverRemoved()
    {
        Assert.False(_session.CanRemove(1));
        Assert.True(_session.CanRemove(0) && _session.CanRemove(3));
        Assert.False(_session.CanRemove(4));
        Assert.Equal([3, 0], _session.Removals([3, 1, 0, 3, 9]));
    }

    [Fact]
    public void NothingIsEditableWhileThePlayerCannotTakeEdits()
    {
        PlaybackSession locked = new(Queue, canEdit: false);
        Assert.Empty(locked.Removals([0]));
        Assert.Null(locked.Enqueueable([VideoId.Create("x")]));
        Assert.False(locked.CanMove(0, 2));
    }

    [Fact]
    public void EnqueueTakesTheFirstTwoHundredTracks()
    {
        Assert.Null(_session.Enqueueable([]));
        Assert.Equal([VideoId.Create("x")], _session.Enqueueable([VideoId.Create("x")]));
        VideoId[] full = [.. Enumerable.Range(1, PlaybackRules.MaxEnqueueBatch).Select(i => VideoId.Create($"id{i}"))];
        Assert.Equal(PlaybackRules.MaxEnqueueBatch, _session.Enqueueable(full)!.Count);
        Assert.Equal(full, _session.Enqueueable([.. full, VideoId.Create("over")]));
    }

    [Fact]
    public void TheEnqueueBatchSurvivesTheCallerClearingItsList()
    {
        List<VideoId> selection = [VideoId.Create("x"), VideoId.Create("y")];
        IReadOnlyList<VideoId>? batch = _session.Enqueueable(selection);
        selection.Clear();
        Assert.Equal([VideoId.Create("x"), VideoId.Create("y")], batch);
    }

    [Fact]
    public void MoveNeedsTwoDifferentRows()
    {
        Assert.True(_session.CanMove(0, 3));
        Assert.False(_session.CanMove(2, 2));
        Assert.False(_session.CanMove(0, 4));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(2, null)]
    [InlineData(3, 2)]
    [InlineData(1, null)]
    public void PlayNextGoesRightAfterThePlayingRow(int index, int? destination) =>
        Assert.Equal(destination, _session.PlayNextDestination(index));

    [Fact]
    public void UndoFindsTheAddedRowsByVideoId()
    {
        PlaybackSession next = new([Entry("a", current: true), Entry("x"), Entry("y"), Entry("b")], canEdit: true);
        Assert.Equal([2, 1], next.RowsAdded([VideoId.Create("x"), VideoId.Create("y")], playNext: true));
        PlaybackSession end = new([Entry("a", current: true), Entry("b"), Entry("x")], canEdit: true);
        Assert.Equal([2], end.RowsAdded([VideoId.Create("x")], playNext: false));
        Assert.Empty(end.RowsAdded([VideoId.Create("z")], playNext: false));
        Assert.Empty(end.RowsAdded([VideoId.Create("x"), VideoId.Create("y"), VideoId.Create("z"), VideoId.Create("w")], playNext: false));
    }
}
