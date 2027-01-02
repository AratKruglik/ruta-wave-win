using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Components;
using RutaWave.Presentation.NowPlaying;
using Xunit;

namespace RutaWave.Presentation.Tests.Components;

public sealed class TrackSelectionTests
{
    private static readonly string[] Order = ["a", "b", "c", "d", "e"];

    [Fact]
    public void ToggleAddsAndRemovesAndMovesTheAnchor()
    {
        TrackSelection selection = Selecting("b", "d");
        AssertKeys(selection, "b", "d");
        Assert.Equal("d", selection.Anchor);
        selection.Toggle("b");
        AssertKeys(selection, "d");
    }

    [Fact]
    public void ExtendSelectsTheRangeInBothDirectionsAndKeepsTheAnchor()
    {
        TrackSelection selection = Selecting("c");
        selection.ExtendTo("e", Order);
        AssertKeys(selection, "c", "d", "e");
        Assert.Equal("c", selection.Anchor);
        selection.ExtendTo("a", Order);
        AssertKeys(selection, "a", "b", "c");
        Assert.Equal("c", selection.Anchor);
    }

    [Fact]
    public void ExtendWithoutAnAnchorSelectsOneRow()
    {
        TrackSelection selection = new();
        selection.ExtendTo("d", Order);
        AssertKeys(selection, "d");
        Assert.Equal("d", selection.Anchor);
    }

    [Fact]
    public void SelectAllAndClear()
    {
        TrackSelection selection = new();
        selection.SelectAll(Order);
        Assert.Equal(5, selection.Count);
        selection.Clear();
        Assert.True(selection.IsEmpty);
        Assert.Null(selection.Anchor);
    }

    [Fact]
    public void RetainDropsRowsThatLeftTheList()
    {
        TrackSelection selection = Selecting("a", "c");
        selection.Retain(["a", "b"]);
        AssertKeys(selection, "a");
        Assert.Null(selection.Anchor);
    }

    [Fact]
    public void OrderedFollowsTheList() => Assert.Equal(["b", "d"], Selecting("d", "b").OrderedIn(Order));

    [Fact]
    public void SongRowKeyPrefersTheSetVideoId()
    {
        Assert.Equal("v", new Track(VideoId.Create("v"), "T").RowKey());
        Assert.Equal("s", new Track(VideoId.Create("v"), "T", PlaylistSetVideoId: "s").RowKey());
    }

    [Fact]
    public void BlockMoveShiftsASingleRowAndABlock()
    {
        TrackSelection single = Selecting("c");
        Assert.Equal((1, 2), single.BlockMove(Order, isUp: true));
        Assert.Equal((3, 2), single.BlockMove(Order, isUp: false));
        TrackSelection block = Selecting("b", "c");
        Assert.Equal((0, 2), block.BlockMove(Order, isUp: true));
        Assert.Equal((3, 1), block.BlockMove(Order, isUp: false));
    }

    [Fact]
    public void BlockMoveStopsAtTheEdges()
    {
        Assert.Null(Selecting("a", "b").BlockMove(Order, isUp: true));
        Assert.Null(Selecting("d", "e").BlockMove(Order, isUp: false));
    }

    [Fact]
    public void BlockMoveRefusesAGappedOrEmptySelection()
    {
        Assert.Null(Selecting("a", "c").BlockMove(Order, isUp: true));
        Assert.Null(new TrackSelection().BlockMove(Order, isUp: false));
    }

    [Fact]
    public void ShiftQueueKeysMovesKeysAndAnchor()
    {
        TrackSelection selection = Selecting("q2", "q3");
        selection.ShiftQueueKeys(-1);
        AssertKeys(selection, "q1", "q2");
        Assert.Equal("q2", selection.Anchor);
    }

    [Fact]
    public void MoveWithoutSelectionPicksFirstOnDownAndLastOnUp()
    {
        TrackSelection down = new();
        Assert.Equal("a", down.Move(isUp: false, isExtending: false, Order));
        AssertKeys(down, "a");
        TrackSelection up = new();
        Assert.Equal("e", up.Move(isUp: true, isExtending: true, Order));
        AssertKeys(up, "e");
    }

    [Fact]
    public void MoveStepsAndReplacesTheSelection()
    {
        TrackSelection selection = Selecting("c");
        _ = selection.Move(isUp: false, isExtending: false, Order);
        AssertKeys(selection, "d");
        Assert.Equal("d", selection.Anchor);
        Assert.Equal("d", selection.Cursor);
    }

    [Fact]
    public void MoveStopsAtTheEdges()
    {
        Assert.Equal("a", Selecting("a").Move(isUp: true, isExtending: false, Order));
        Assert.Equal("e", Selecting("e").Move(isUp: false, isExtending: false, Order));
    }

    [Fact]
    public void ShiftMoveExtendsAndFlipsPastTheAnchor()
    {
        TrackSelection selection = Selecting("b");
        _ = selection.Move(isUp: false, isExtending: true, Order);
        _ = selection.Move(isUp: false, isExtending: true, Order);
        AssertKeys(selection, "b", "c", "d");
        for (int i = 0; i < 3; i++)
        {
            _ = selection.Move(isUp: true, isExtending: true, Order);
        }

        AssertKeys(selection, "a", "b");
        Assert.Equal("b", selection.Anchor);
    }

    [Fact]
    public void PlainMoveAfterARangeCollapsesToTheNeighbour()
    {
        TrackSelection selection = Selecting("b");
        selection.ExtendTo("d", Order);
        _ = selection.Move(isUp: false, isExtending: false, Order);
        AssertKeys(selection, "e");
    }

    [Fact]
    public void SelectAllPutsTheCursorOnTheLastRow()
    {
        TrackSelection selection = new();
        selection.SelectAll(Order);
        Assert.Equal("e", selection.Cursor);
        Assert.Equal("a", selection.Anchor);
        _ = selection.Move(isUp: true, isExtending: true, Order);
        AssertKeys(selection, "a", "b", "c", "d");
    }

    [Fact]
    public void ToggleAndExtendMoveTheCursor()
    {
        TrackSelection selection = Selecting("b");
        Assert.Equal("b", selection.Cursor);
        selection.ExtendTo("d", Order);
        Assert.Equal("d", selection.Cursor);
    }

    [Fact]
    public void ClearAndRetainDropTheCursor()
    {
        TrackSelection selection = Selecting("b", "c");
        selection.Retain(["a", "b"]);
        Assert.Null(selection.Cursor);
        selection.Toggle("a");
        selection.Clear();
        Assert.Null(selection.Cursor);
    }

    [Fact]
    public void ShiftQueueKeysShiftsTheCursor()
    {
        TrackSelection selection = Selecting("q2");
        selection.ShiftQueueKeys(1);
        Assert.Equal("q3", selection.Cursor);
    }

    [Fact]
    public void ActiveCursorIsNilWhenTheCursorRowWasDeselected()
    {
        TrackSelection selection = Selecting("b");
        Assert.Equal("b", selection.ActiveCursor);
        selection.Toggle("b");
        Assert.Null(selection.ActiveCursor);
    }

    [Fact]
    public void MoveOnAnEmptyOrderReturnsNil() =>
        Assert.Null(new TrackSelection().Move(isUp: false, isExtending: false, []));

    [Fact]
    public void DistinctKeysSuffixesLaterDuplicates() =>
        Assert.Equal(["a", "b", "a#2", "a#3"], TrackSelection.DistinctKeys(["a", "b", "a", "a"]));

    [Fact]
    public void SelectOnlyReplacesTheSelectionAndAnchorsOnTheRow()
    {
        TrackSelection selection = Selecting("a", "b");
        selection.SelectOnly("c");
        selection.ExtendTo("d", ["a", "b", "c", "d"]);
        AssertKeys(selection, "c", "d");
    }

    [Theory]
    [InlineData(false, false, true, 1, RowClick.SelectOnly)]
    [InlineData(false, false, true, 2, RowClick.Play)]
    [InlineData(false, false, true, 3, RowClick.Ignore)]
    [InlineData(false, false, false, 0, RowClick.Play)]
    [InlineData(true, false, true, 1, RowClick.Toggle)]
    [InlineData(false, true, true, 2, RowClick.Extend)]
    [InlineData(false, false, true, 4, RowClick.Ignore)]
    [InlineData(true, false, true, 2, RowClick.Toggle)]
    [InlineData(false, true, true, 1, RowClick.Extend)]
    [InlineData(true, true, true, 1, RowClick.Extend)]
    public void RowClickDecision(bool isCtrl, bool isShift, bool isMouse, int clickCount, RowClick expected) =>
        Assert.Equal(expected, RowClicks.Decide(isCtrl, isShift, isMouse, clickCount));

    [Fact]
    public void APlainClickSetsTheRowThatReturnActsOn()
    {
        TrackSelection selection = new();
        selection.SelectAll(["a", "b", "c"]);
        selection.SelectOnly("b");
        AssertKeys(selection, "b");
        Assert.Equal("b", selection.ActiveCursor);
    }

    private static TrackSelection Selecting(params string[] keys)
    {
        TrackSelection selection = new();
        foreach (string key in keys)
        {
            selection.Toggle(key);
        }

        return selection;
    }

    private static void AssertKeys(TrackSelection selection, params string[] keys) =>
        Assert.Equal(keys, selection.Keys.Order(StringComparer.Ordinal));
}
