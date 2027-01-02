using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Components;
using RutaWave.Presentation.NowPlaying;
using Xunit;

namespace RutaWave.Presentation.Tests.Components;

/// <summary>What the macOS <c>.trackSelection</c> list modifier and the row's drag payload do, without a view.</summary>
public sealed class TrackListSelectionTests
{
    private int _changes;

    [Fact]
    public void AClickSelectsAndTellsTheRows()
    {
        TrackListSelection list = Make(Song("a"), Song("b"), Song("c"));
        Assert.Equal(RowClick.SelectOnly, list.Click("b", isCtrl: false, isShift: false, isMouse: true, clickCount: 1));
        Assert.True(list.IsSelected("b"));
        Assert.Equal(1, _changes);
        _ = list.Click("c", isCtrl: false, isShift: true, isMouse: true, clickCount: 1);
        Assert.Equal(["b", "c"], list.SelectedKeys);
        Assert.Equal(["b", "c"], list.SelectedSongs.Select(song => song.Title));
    }

    [Fact]
    public void EveryClickAsksForKeyboardFocusAgain()
    {
        TrackListSelection list = Make(Song("a"));
        int requests = 0;
        list.FocusRequested += (_, _) => requests++;
        _ = list.Click("a", isCtrl: false, isShift: false, isMouse: true, clickCount: 1);
        _ = list.Click("a", isCtrl: false, isShift: false, isMouse: true, clickCount: 1);
        Assert.Equal(2, requests);
    }

    [Fact]
    public void ADoubleClickPlaysWithoutTouchingTheSelection()
    {
        TrackListSelection list = Make(Song("a"), Song("b"));
        list.SelectAll();
        Assert.Equal(RowClick.Play, list.Click("a", isCtrl: false, isShift: false, isMouse: true, clickCount: 2));
        Assert.Equal(["a", "b"], list.SelectedKeys);
    }

    [Fact]
    public void ARepeatedSongIsTwoRows()
    {
        TrackListSelection list = Make(Song("a"), Song("a"));
        Assert.Equal(["a", "a#2"], list.Keys);
        list.Toggle("a#2");
        Assert.False(list.IsSelected("a"));
        Assert.True(list.IsSelected("a#2"));
    }

    [Fact]
    public void RowsThatLeaveTheListLeaveTheSelection()
    {
        TrackListSelection list = Make(Song("a"), Song("b"), Song("c"));
        list.SelectAll();
        list.Show([Song("a"), Song("d")]);
        Assert.Equal(["a"], list.SelectedKeys);
    }

    [Fact]
    public void SelectingInOneListOfAPageClearsTheOther()
    {
        SelectionScope scope = new();
        TrackListSelection first = new(scope), second = new(scope);
        first.Show([Song("a")]);
        second.Show([Song("a")]);
        first.SelectAll();
        second.SelectAll();
        Assert.Empty(first.SelectedKeys);
        Assert.Equal(["a"], second.SelectedKeys);
    }

    [Fact]
    public void OnlySongsThatCanPlayGoToTheQueueOrAPlaylist()
    {
        TrackListSelection list = Make(Song("a"), Song("gone") with { IsAvailable = false });
        list.SelectAll();
        Assert.Equal(["a"], list.QueueableSongs.Select(song => song.Title));
    }

    [Fact]
    public void ASelectedRowDragsTheWholeSelection()
    {
        TrackListSelection list = Make(Song("a", "s1"), Song("b", "s2"), Song("c", "s3"));
        _ = list.Click("s1", isCtrl: false, isShift: false, isMouse: true, clickCount: 1);
        _ = list.Click("s3", isCtrl: true, isShift: false, isMouse: true, clickCount: 1);
        Assert.Equal(new TrackDrag(["a", "c"], SetVideoIds: ["s1", "s3"]), list.DragOf("s3", sourcePlaylistId: null));
        Assert.Equal(new TrackDrag(["b"], SourcePlaylistId: "VLPL1", SetVideoIds: ["s2"]), list.DragOf("s2", "VLPL1"));
    }

    [Fact]
    public void ALargeSelectionDragsItsFirstRows()
    {
        TrackListSelection list = Make([.. Enumerable.Range(0, TrackDrag.MaxRows + 20).Select(i => Song($"v{i}", $"s{i}"))]);
        list.SelectAll();
        TrackDrag? drag = list.DragOf("s0", "VLPL1");
        Assert.Equal(TrackDrag.MaxRows, drag?.VideoIds.Count);
        Assert.Equal(TrackDrag.MaxRows, drag?.SetVideoIds.Count);
        Assert.True(drag?.IsValid);
    }

    [Fact]
    public void ARowThatIsGoneDragsNothing() => Assert.Null(Make(Song("a")).DragOf("b", null));

    private static Track Song(string id, string? setVideoId = null) => new(VideoId.Create(id), id, PlaylistSetVideoId: setVideoId);

    private TrackListSelection Make(params Track[] songs)
    {
        TrackListSelection list = new(new SelectionScope());
        list.Show(songs);
        list.Changed += (_, _) => _changes++;
        return list;
    }
}
