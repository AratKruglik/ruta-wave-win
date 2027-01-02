using RutaWave.Presentation.Entity;
using Xunit;

namespace RutaWave.Presentation.Tests.Entity;

/// <summary>Where a row dropped on an own playlist goes (macOS <c>PlaylistRowDropDelegate</c>).</summary>
public sealed class PlaylistDropTargetTests
{
    private static readonly string[] Order = ["a", "b", "c"];

    [Fact]
    public void TheTopHalfOfARowIsBeforeItAndTheBottomHalfAfter()
    {
        Assert.Equal(new PlaylistDropTarget.Before("b"), PlaylistDropTarget.Resolve("b", y: 27, rowHeight: 56, canDropAfter: true));
        Assert.Equal(new PlaylistDropTarget.After("b"), PlaylistDropTarget.Resolve("b", y: 28, rowHeight: 56, canDropAfter: true));
    }

    [Fact]
    public void NothingGoesAfterTheLastLoadedRowWhileMoreAreComing()
    {
        Assert.Null(PlaylistDropTarget.Resolve("c", y: 50, rowHeight: 56, canDropAfter: false));
        Assert.Equal(new PlaylistDropTarget.Before("c"), PlaylistDropTarget.Resolve("c", y: 5, rowHeight: 56, canDropAfter: false));
    }

    [Fact]
    public void TheMovedRowsGoBeforeTheRowTheLineIsOver()
    {
        Assert.Equal("b", new PlaylistDropTarget.Before("b").RowBelow(Order));
        Assert.Equal("c", new PlaylistDropTarget.After("b").RowBelow(Order));
        Assert.Null(new PlaylistDropTarget.After("c").RowBelow(Order));
        Assert.Null(new PlaylistDropTarget.ListEnd().RowBelow(Order));
    }

    [Fact]
    public void AStepWithTheKeyboardMovesTheNeighbourOverTheBlock()
    {
        Assert.Equal(("a", "c"), PlaylistDropTarget.NeighbourMove((0, 1), Order));
        Assert.Equal(("a", null), PlaylistDropTarget.NeighbourMove((0, 2), Order));
        Assert.Equal(("c", "b"), PlaylistDropTarget.NeighbourMove((2, 1), Order));
    }
}
