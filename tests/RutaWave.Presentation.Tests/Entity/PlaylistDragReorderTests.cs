using RutaWave.Music.Library;
using RutaWave.Music.Tests.Library;
using RutaWave.Presentation.Entity;
using RutaWave.Presentation.Shell;
using Xunit;
using static RutaWave.Presentation.Tests.Entity.EntityPages;

namespace RutaWave.Presentation.Tests.Entity;

public sealed class PlaylistDragReorderTests : IDisposable
{
    private readonly SingleThreadedContext _context = SingleThreadedContext.Install();
    private readonly List<IReadOnlyList<PlaylistEdit>> _sent = [];
    private readonly ToastCenter _toasts = new();

    public void Dispose() => _context.Dispose();

    private EntityViewModel Loaded(string[] ids, bool failing = false)
    {
        EntityViewModel model = Model(
            Stub with
            {
                Playlist = (_, _) => Task.FromResult(OwnPlaylist(ids)),
                Edit = (_, edits) =>
                {
                    _sent.Add(edits);
                    return failing ? throw Failure() : NoRows();
                },
            },
            toasts: _toasts);
        _ = model.LoadAsync(cancellationToken: TestContext.Current.CancellationToken);
        _context.Drain();
        return model;
    }

    [Fact]
    public void DroppingTwoSelectedRowsSendsOneRequestOneToastAndOneUndo()
    {
        EntityViewModel model = Loaded(["a", "b", "c", "d", "e"]);
        model.MoveRows(["sb", "sd"], "sa");
        Assert.Equal(["b", "d", "a", "c", "e"], TrackIds(model));
        _context.Drain();
        Assert.True(_toasts.Toast?.HasUndo);
        Assert.Equal([new PlaylistEdit.Move("sb", "sa"), new PlaylistEdit.Move("sd", "sa")], Assert.Single(_sent));
        Assert.Equal("Moved 2 songs", _toasts.Message);
    }

    [Fact]
    public void UndoOfABlockMoveRestoresTheOrderWithOneRequestAndRedoReplaysIt()
    {
        EntityViewModel model = Loaded(["a", "b", "c", "d", "e"]);
        model.MoveRows(["sb", "sd"], "sa");
        _context.Drain();
        _toasts.Undo();
        _context.Drain();
        Assert.Equal(["a", "b", "c", "d", "e"], TrackIds(model));
        Assert.Equal(2, _sent.Count);
        Assert.Equal(["sb", "sd"], _sent[1].Cast<PlaylistEdit.Move>().Select(move => move.SetVideoId));
        Assert.True(_toasts.UndoHistory.CanRedo);
        _toasts.UndoHistory.Redo();
        _context.Drain();
        Assert.Equal(["b", "d", "a", "c", "e"], TrackIds(model));
        Assert.Equal(3, _sent.Count);
        Assert.Equal(2, _sent[2].Count);
    }

    [Fact]
    public void RowsThatAreNotInThePlaylistAreIgnored()
    {
        EntityViewModel model = Loaded(["a", "b", "c"]);
        model.MoveRows(["foreign"], "sa");
        model.MoveRows(["sb"], "missing");
        _context.Drain();
        Assert.Equal(["a", "b", "c"], TrackIds(model));
        Assert.Empty(_sent);
        Assert.Null(_toasts.Toast);
    }

    [Fact]
    public void ASingleRowKeepsTheExistingToast()
    {
        EntityViewModel model = Loaded(["a", "b", "c"]);
        model.MoveRows(["sc"], "sa");
        _context.Drain();
        Assert.True(_toasts.Toast?.HasUndo);
        Assert.Equal("Moved in playlist", _toasts.Message);
    }

    [Fact]
    public void DroppingOnTheLowerHalfOfARowPlacesTheRowAfterIt()
    {
        EntityViewModel model = Loaded(["a", "b", "c", "d"]);
        model.MoveRows(["sa"], "sd");
        Assert.Equal(["b", "c", "a", "d"], TrackIds(model));
        _context.Drain();
        Assert.Single(_sent);
    }

    [Fact]
    public void DroppingAfterTheLastRowMovesToTheEndOfThePlaylist()
    {
        EntityViewModel model = Loaded(["a", "b", "c"]);
        model.MoveRows(["sa"], null);
        Assert.Equal(["b", "c", "a"], TrackIds(model));
        _context.Drain();
        Assert.Equal([new PlaylistEdit.Move("sa", null)], Assert.Single(_sent));
    }

    [Fact]
    public void ADropThatKeepsTheOrderSendsNothingAndShowsNoToast()
    {
        EntityViewModel model = Loaded(["a", "b", "c"]);
        model.MoveRows(["sb"], "sc");
        model.MoveRows(["sb"], "sb");
        model.MoveRows(["sa", "sb"], "sc");
        _context.Drain();
        Assert.Equal(["a", "b", "c"], TrackIds(model));
        Assert.Empty(_sent);
        Assert.Null(_toasts.Toast);
    }

    [Fact]
    public void ANonContiguousSelectionBecomesOneBlockInListOrder()
    {
        EntityViewModel model = Loaded(["a", "b", "c", "d", "e"]);
        model.MoveRows(["sd", "sb"], "se");
        Assert.Equal(["a", "c", "b", "d", "e"], TrackIds(model));
    }

    [Fact]
    public void AFailedBlockMoveRestoresTheWholeBlockAndReportsTheError()
    {
        List<string> orders = [];
        EntityViewModel model = Loaded(["a", "b", "c", "d", "e"], failing: true);
        model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(EntityViewModel.State))
            {
                orders.Add(string.Concat(TrackIds(model)));
            }
        };
        model.MoveRows(["sb", "sd"], "sa");
        _context.Drain();
        Assert.Equal(["bdace", "abcde"], orders);
        Assert.Equal("Couldn't update the playlist", _toasts.Message);
    }
}
