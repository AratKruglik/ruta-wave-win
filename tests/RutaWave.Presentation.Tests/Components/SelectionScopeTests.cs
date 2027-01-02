using RutaWave.Presentation.Components;
using Xunit;

namespace RutaWave.Presentation.Tests.Components;

public sealed class SelectionScopeTests
{
    [Fact]
    public void SelectingInAnotherListClearsThePreviousOne()
    {
        SelectionScope scope = new();
        SongList first = new(), second = new(), third = new();
        first.Select(selection => selection.SelectAll(["a", "b"]), scope);
        second.Select(selection => selection.Toggle("c"), scope);
        Assert.True(first.Selection.IsEmpty);
        Assert.Null(first.Selection.Anchor);
        third.Select(selection => selection.Move(isUp: false, isExtending: false, ["d"]), scope);
        Assert.True(second.Selection.IsEmpty);
        Assert.Equal(["d"], third.Selection.Keys);
    }

    [Fact]
    public void AListKeepsItsOwnSelectionWhileItGrows()
    {
        SelectionScope scope = new();
        SongList list = new();
        list.Select(selection => selection.SelectOnly("a"), scope);
        list.Select(selection => selection.ExtendTo("c", ["a", "b", "c"]), scope);
        Assert.Equal(["a", "b", "c"], list.Selection.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void SeparateScopesDoNotDisturbEachOther()
    {
        SongList page = new(), upNext = new();
        page.Select(selection => selection.SelectOnly("a"), new SelectionScope());
        upNext.Select(selection => selection.SelectOnly("q0"), new SelectionScope());
        Assert.Equal(["a"], page.Selection.Keys);
        Assert.Equal(["q0"], upNext.Selection.Keys);
    }

    private sealed class SongList
    {
        public TrackSelection Selection { get; } = new();

        public void Select(Action<TrackSelection> change, SelectionScope scope)
        {
            change(Selection);
            scope.Claim(this, Selection.Clear);
        }
    }
}
