using RutaWave.Music.Library;
using RutaWave.Music.SharedKernel;
using Xunit;

namespace RutaWave.Music.Tests.Library;

public class PlaylistUndoTests
{
    private static readonly string?[] Rows = ["s0", "s1", "s2", "s3"];

    [Fact]
    public void EachRemovedRowGoesBackBeforeTheNextSurvivingRow()
    {
        Assert.Equal(["s3", "s3"], PlaylistUndo.Placements([1, 2], Rows));
        Assert.Equal(["s1", "s3"], PlaylistUndo.Placements([0, 2], Rows));
    }

    [Fact]
    public void ARowWithNothingSurvivingAfterItStaysAtTheEnd()
    {
        Assert.Equal([null], PlaylistUndo.Placements([3], Rows));
        Assert.Equal([null, null, null, null], PlaylistUndo.Placements([0, 1, 2, 3], Rows));
    }

    [Fact]
    public void RestoreMovesOnlyRowsThatHadASuccessor()
    {
        AddedPlaylistRow[] added =
        [
            new AddedPlaylistRow(VideoId.Create("a"), "n1"),
            new AddedPlaylistRow(VideoId.Create("b"), "n2"),
        ];
        Assert.Equal(
            [new PlaylistEdit.Move("n1", "s3")],
            PlaylistUndo.RestoreMoves(added, ["s3", null]));
    }

    [Fact]
    public void RestoreGivesUpWhenNotEveryRowCameBack()
    {
        AddedPlaylistRow[] added = [new AddedPlaylistRow(VideoId.Create("a"), "n1")];
        Assert.Null(PlaylistUndo.RestoreMoves(added, ["s3", null]));
    }

    [Fact]
    public void UndoingAnAddRemovesTheAddedRows()
    {
        AddedPlaylistRow[] added = [new AddedPlaylistRow(VideoId.Create("a"), "n1")];
        Assert.Equal(
            [new PlaylistEdit.Remove(VideoId.Create("a"), "n1")],
            PlaylistUndo.Removing(added));
    }
}
