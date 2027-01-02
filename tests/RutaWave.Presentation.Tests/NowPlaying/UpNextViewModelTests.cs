using RutaWave.Music.Catalog;
using RutaWave.Music.Playback;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Components;
using RutaWave.Presentation.Entity;
using RutaWave.Presentation.Navigation;
using RutaWave.Presentation.NowPlaying;
using RutaWave.Presentation.Tests.Account;
using Xunit;
using static RutaWave.Presentation.Tests.NowPlaying.Harness;

namespace RutaWave.Presentation.Tests.NowPlaying;

public sealed class UpNextViewModelTests
{
    [Fact]
    public void ListsTheQueueWithThePlayingRow()
    {
        using UpNext page = new(Entry("a"), Entry("b", current: true), Entry("a"));
        Assert.Equal(["a", "b", "a"], page.Ids);
        Assert.Equal(3, page.Model.Rows.Select(row => row.Key).Distinct().Count());
        Assert.Equal(1, page.Model.CurrentIndex);
        Assert.Equal(page.Model.Rows[1].Key, page.Model.CurrentKey);
        Assert.Equal(UpNextState.Queue, page.Model.State);
    }

    [Fact]
    public void AnEmptyQueueIsLoadingUntilTheDetailsAreIn()
    {
        TaskCompletionSource<WatchNext> next = new();
        using UpNext page = new(new Harness(watchNext: (_, _) => next.Task));
        Assert.Equal(UpNextState.Empty, page.Model.State);
        Assert.False(page.Model.IsSourceLoading);

        page.Play("a");
        Assert.Equal(UpNextState.Loading, page.Model.State);
        Assert.True(page.Model.IsSourceLoading);

        next.SetResult(Next("a") with { PlayingFrom = "My mix" });
        page.Harness.Settle();
        Assert.Equal(UpNextState.Empty, page.Model.State);
        Assert.False(page.Model.IsSourceLoading);
        Assert.Equal("My mix", page.Model.PlayingFrom);
    }

    [Fact]
    public void AFailedLoadIsNotLoading()
    {
        using UpNext page = new(new Harness(watchNext: (_, _) => throw new RemoteException(RemoteFailure.Transient)));
        page.Play("a");
        Assert.Equal(UpNextState.Empty, page.Model.State);
        Assert.False(page.Model.IsSourceLoading);
    }

    [Theory]
    [InlineData("PL1", true)]
    [InlineData("OLAK5uy_1", true)]
    [InlineData("RDAMVM1", false)]
    public void TheSourceOpensItsPageAndClosesThisOne(string playlistId, bool hasPage)
    {
        using UpNext page = new(new Harness(watchNext: (_, _) =>
            Task.FromResult(Next("a", playlistId: playlistId) with { PlayingFrom = "Road trip" })));
        page.Play("a");
        page.Navigation.IsPlayerPagePresented = true;
        Assert.Equal(hasPage, page.Model.HasSourcePage);

        page.Model.OpenSource();
        Assert.Equal(!hasPage, page.Navigation.IsPlayerPagePresented);
        Assert.Equal(hasPage ? [new Route.Playlist("VL" + playlistId)] : [], page.Navigation.PathFor(page.Navigation.Selection));
    }

    [Fact]
    public void AChipRestartsTheRadioAndIsOffWhileTheQueueIsLocked()
    {
        WatchTarget target = new(Id("a"), List("RD2"));
        using UpNext page = new(new Harness(watchNext: (_, _) => Task.FromResult(
            Next("a") with { Chips = [new Chip("All", IsSelected: true, WatchTarget: new WatchTarget(Id("a"), List("RD1"))), new Chip("2000s", WatchTarget: target)] })));
        page.Play("a");
        Assert.Equal(["All", "2000s"], page.Model.Chips.Select(chip => chip.Title));
        Assert.True(page.Model.CanEdit);

        page.Harness.Player.IsAd = true;
        page.Harness.Emit(new PlaybackEvent.AdChanged(true));
        Assert.False(page.Model.CanEdit);

        page.Harness.Player.IsAd = false;
        page.Harness.Emit(new PlaybackEvent.AdChanged(false));
        page.Model.SelectChip(page.Model.Chips[1]);
        Assert.Equal(Load("a", "RD2"), page.Harness.Player.Last);
    }

    [Fact]
    public void SavesTheSongsOfTheQueue()
    {
        using UpNext page = new();
        Assert.False(page.Model.CanSave);
        page.Report(Entry("a", current: true), Entry("b"));
        Assert.True(page.Model.CanSave);
        Assert.Equal([Id("a"), Id("b")], page.Model.SongsToSave);
    }

    [Fact]
    public void ARowPlaysAtItsPlaceInTheQueue()
    {
        using UpNext page = new(Entry("a", current: true), Entry("b"), Entry("a"));
        page.Model.Jump(page.Model.Rows[2].Key);
        Assert.Equal(new PlayerCommand.PlayQueueItem(2), page.Harness.Player.Last);
    }

    // ---- The list is replaced with every message of the player ----

    [Fact]
    public void TheSelectionFollowsItsRowWhenAnEarlierOneIsRemoved()
    {
        using UpNext page = new(Entry("a", current: true), Entry("b"), Entry("c"), Entry("d"));
        page.Select(2);
        page.Report(Entry("a", current: true), Entry("c"), Entry("d"));
        Assert.Equal(["c"], page.Selected);
        Assert.Equal(1, page.Model.Selection.Count);
    }

    [Fact]
    public void RowsKeepTheirKeysWhenOneMoves()
    {
        using UpNext page = new(Entry("a", current: true), Entry("b"), Entry("c"), Entry("d"));
        string[] keys = [.. page.Model.Rows.Select(row => row.Key)];
        page.Report(Entry("a", current: true), Entry("c"), Entry("d"), Entry("b"));
        Assert.Equal([keys[0], keys[2], keys[3], keys[1]], page.Model.Rows.Select(row => row.Key));
    }

    [Fact]
    public void TheOtherCopyOfASongStaysSelected()
    {
        using UpNext page = new(Entry("a", current: true), Entry("b"), Entry("x"), Entry("b"));
        page.Select(3);
        page.Report(Entry("a", current: true), Entry("x"), Entry("b"));
        Assert.Equal(page.Model.Rows[2].Key, Assert.Single(page.Model.Selection.SelectedKeys));
    }

    [Fact]
    public void AnotherQueueDropsTheSelection()
    {
        using UpNext page = new(Entry("a", current: true), Entry("b"));
        page.Select(1);
        page.Report(Entry("x", current: true), Entry("y"));
        Assert.Equal(0, page.Model.Selection.Count);
    }

    [Fact]
    public void ANewKeyIsNeverOneThatWasUsed()
    {
        using UpNext page = new(Entry("a", current: true), Entry("b"));
        string gone = page.Model.Rows[1].Key;
        page.Report(Entry("a", current: true));
        page.Report(Entry("a", current: true), Entry("c"));
        Assert.NotEqual(gone, page.Model.Rows[1].Key);
    }

    // ---- Edits ----

    [Fact]
    public void RemovesTheSelectedRowsByTheirPlaces()
    {
        using UpNext page = new(Entry("a", current: true), Entry("b"), Entry("c"), Entry("d"));
        page.Model.Remove([page.Model.Rows[1].Key, page.Model.Rows[3].Key]);
        Assert.Equal([new PlayerCommand.RemoveQueueItem(3), new PlayerCommand.RemoveQueueItem(1)], page.Harness.Player.Sent);
        Assert.Null(page.Harness.Toasts.Message);
        page.Report(Entry("a", current: true), Entry("c"));
        Assert.Equal("Removed 2 songs", page.Harness.Toasts.Message);
    }

    [Fact]
    public void PlayNextMovesTheRowBehindThePlayingOne()
    {
        using UpNext page = new(Entry("a", current: true), Entry("b"), Entry("c"));
        page.Model.PlayNext(page.Model.Rows[2].Key);
        Assert.Equal(new PlayerCommand.MoveQueueItem(2, 1), page.Harness.Player.Last);
    }

    [Theory]
    [InlineData(0, 2, 1)]
    [InlineData(0, null, 3)]
    [InlineData(3, 1, 1)]
    public void ADraggedRowLandsBeforeTheRowBelowTheLine(int from, int? before, int to)
    {
        using UpNext page = new(Entry("a", current: true), Entry("b"), Entry("c"), Entry("d"));
        TrackDrag drag = page.Model.Selection.DragOf(page.Model.Rows[from].Key, UpNextViewModel.DragSource)!;
        Assert.True(drag.IsValid);
        page.Model.DropRow(before is { } row ? new PlaylistDropTarget.Before(page.Model.Rows[row].Key) : new PlaylistDropTarget.ListEnd());
        Assert.Equal(new PlayerCommand.MoveQueueItem(from, to), page.Harness.Player.Last);
    }

    /// <summary>As in the macOS list, where a drag inside it takes the row under the pointer.</summary>
    [Fact]
    public void OnlyTheGrabbedRowOfASelectionMoves()
    {
        using UpNext page = new(Entry("a", current: true), Entry("b"), Entry("c"), Entry("d"));
        page.Model.Selection.SelectAll();
        _ = page.Model.Selection.DragOf(page.Model.Rows[2].Key, UpNextViewModel.DragSource);
        page.Model.DropRow(new PlaylistDropTarget.After(page.Model.Rows[3].Key));
        Assert.Equal([new PlayerCommand.MoveQueueItem(2, 3)], page.Harness.Player.Sent);
    }

    [Fact]
    public void ARowDroppedWhereItWasStays()
    {
        using UpNext page = new(Entry("a", current: true), Entry("b"), Entry("c"));
        _ = page.Model.Selection.DragOf(page.Model.Rows[1].Key, UpNextViewModel.DragSource);
        page.Model.DropRow(new PlaylistDropTarget.Before(page.Model.Rows[2].Key));
        page.Model.DropRow(new PlaylistDropTarget.Before(page.Model.Rows[1].Key));
        Assert.Empty(page.Harness.Player.Sent);
    }

    [Fact]
    public void DroppedSongsAreAppended()
    {
        using UpNext page = new(Entry("a", current: true));
        Assert.True(page.Model.Append(new TrackDrag(["x", "y"])));
        Assert.Equal(new PlayerCommand.Enqueue([Id("x"), Id("y")], PlayNext: false), page.Harness.Player.Last);
    }

    [Fact]
    public void AKeyboardMoveKeepsTheSelectionOnItsRows()
    {
        using UpNext page = new(Entry("a", current: true), Entry("b"), Entry("c"), Entry("d"));
        page.Select(1, 2);
        page.Step(isUp: false);
        Assert.Equal(new PlayerCommand.MoveQueueItem(3, 1), page.Harness.Player.Last);
        page.Report(Entry("a", current: true), Entry("d"), Entry("b"), Entry("c"));
        Assert.Equal(["b", "c"], page.Selected);
    }

    /// <summary>A held key repeats faster than the page answers, and a second step counted from the old order would undo the first.</summary>
    [Fact]
    public void AStepWaitsForTheOneBeforeIt()
    {
        using UpNext page = new(Entry("a", current: true), Entry("b"), Entry("c"), Entry("d"));
        page.Select(1);
        page.Step(isUp: false);
        page.Step(isUp: false);
        Assert.Equal([new PlayerCommand.MoveQueueItem(2, 1)], page.Harness.Player.Sent);
        page.Report(Entry("a", current: true), Entry("c"), Entry("b"), Entry("d"));
        Assert.Equal(new PlayerCommand.MoveQueueItem(3, 2), page.Harness.Player.Last);
        page.Report(Entry("a", current: true), Entry("c"), Entry("d"), Entry("b"));
        Assert.Equal(2, page.Harness.Player.Sent.Count);
        Assert.Equal(["b"], page.Selected);
    }

    [Fact]
    public void AfterARefusedStepTheNextOneStartsAgain()
    {
        using UpNext page = new(Entry("a", current: true), Entry("b"), Entry("c"), Entry("d"));
        page.Select(1);
        page.Step(isUp: false);
        page.Step(isUp: false);
        page.Harness.Clock.Advance(TimeSpan.FromSeconds(3));
        page.Step(isUp: false);
        Assert.Equal([new PlayerCommand.MoveQueueItem(2, 1), new PlayerCommand.MoveQueueItem(2, 1)], page.Harness.Player.Sent);
        page.Report(Entry("a", current: true), Entry("c"), Entry("b"), Entry("d"));
        Assert.Equal(2, page.Harness.Player.Sent.Count);
    }

    // ---- Scrolling to the playing row ----

    [Fact]
    public void AnotherTrackScrollsToItsRow()
    {
        using UpNext page = new(Entry("a", current: true), Entry("b"), Entry("c"));
        page.Model.IsPageVisible = true;
        page.Centred.Clear();
        page.Report(Entry("a"), Entry("b", current: true), Entry("c"));
        Assert.Equal([true], page.Centred);
        // The same track at another place: an edit above it leaves the list where the user scrolled it.
        page.Report(Entry("b", current: true), Entry("c"));
        Assert.Equal([true], page.Centred);
    }

    [Fact]
    public void AnUnseenListScrollsWithoutAnimation()
    {
        using UpNext page = new(Entry("a", current: true), Entry("b"), Entry("c"));
        page.Report(Entry("a"), Entry("b", current: true), Entry("c"));
        page.Model.IsPageVisible = true;
        page.Navigation.PlayerPageTab = PlayerPageTab.Related;
        page.Report(Entry("a"), Entry("b"), Entry("c", current: true));
        page.Navigation.PlayerPageTab = PlayerPageTab.UpNext;
        Assert.Equal([false, false, false, false], page.Centred);
    }

    private sealed class UpNext : IDisposable
    {
        public UpNext(params QueueEntry[] queue)
            : this(new Harness())
        {
            Report(queue);
            Centred.Clear();
            // The volume of the start.
            Harness.Player.Sent.Clear();
        }

        public UpNext(Harness harness)
        {
            Harness = harness;
            harness.Start();
            Model = new UpNextViewModel(harness.Model, Navigation, harness.Clock);
            Model.CenterRequested += (_, isAnimated) => Centred.Add(isAnimated);
        }

        public Harness Harness { get; }

        public NavigationModel Navigation { get; } = new();

        public UpNextViewModel Model { get; }

        public List<bool> Centred { get; } = [];

        public IEnumerable<string> Ids => Model.Rows.Select(row => row.Song.VideoId.RawValue);

        public IEnumerable<string> Selected => Model.Selection.SelectedSongs.Select(song => song.VideoId.RawValue);

        public void Report(params QueueEntry[] queue)
        {
            Harness.Player.ReportQueue(queue);
            Harness.Settle();
        }

        public void Play(string id)
        {
            Harness.Player.Report(Song(id));
            Harness.Settle();
        }

        public void Select(params int[] rows)
        {
            foreach (int row in rows)
            {
                Model.Selection.Toggle(Model.Rows[row].Key);
            }
        }

        public void Step(bool isUp)
        {
            (int from, int to) = Model.Selection.BlockMove(isUp)!.Value;
            Model.Step(from, to);
        }

        public void Dispose()
        {
            Model.Dispose();
            Harness.Dispose();
        }
    }
}
