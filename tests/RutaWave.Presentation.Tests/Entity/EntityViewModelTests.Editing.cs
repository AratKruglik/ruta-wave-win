using RutaWave.Music.Catalog;
using RutaWave.Music.Library;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Entity;
using RutaWave.Presentation.Library;
using RutaWave.Presentation.Shell;
using Xunit;
using static RutaWave.Presentation.Tests.Entity.EntityPages;

namespace RutaWave.Presentation.Tests.Entity;

public sealed partial class EntityViewModelTests
{
    private readonly List<IReadOnlyList<PlaylistEdit>> _edits = [];

    private UndoHistory Undo => _toasts.UndoHistory;

    /// <summary>An own playlist whose edits are recorded; <paramref name="failing"/> says which request, counted from 1, throws what.</summary>
    private EntityViewModel Own(string[] ids, Func<int, IReadOnlyList<PlaylistEdit>, Exception?>? failing = null) => Loaded(
        Lists(OwnPlaylist(ids)) with
        {
            Edit = (_, edits) =>
            {
                _edits.Add(edits);
                return failing?.Invoke(_edits.Count, edits) is { } error ? throw error : AddedRows(edits);
            },
        });

    public enum RejectedAction
    {
        Subscribe,
        AddSuggestion,
        EditDetails,
        RemoveRows,
        MoveRows,
        UndoRemove,
        RedoRemove,
        UndoMove,
        UndoDetails,
    }

    public static TheoryData<RejectedAction, RemoteFailure> Rejections { get; } = new(
        Enum.GetValues<RejectedAction>().SelectMany(action =>
            new[] { RemoteFailure.SessionEnded, RemoteFailure.Unauthorized }.Select(failure => (action, failure))));

    [Theory]
    [MemberData(nameof(Rejections))]
    public void ARejectedChangeSpeaksOnlyWhenTheSessionSurvived(RejectedAction action, RemoteFailure failure)
    {
        int failingEdit = action switch
        {
            RejectedAction.RedoRemove => 4,
            RejectedAction.UndoRemove or RejectedAction.UndoMove or RejectedAction.UndoDetails => 2,
            _ => 1,
        };
        string message = action switch
        {
            RejectedAction.Subscribe => "Couldn't update the subscription",
            RejectedAction.AddSuggestion => "Couldn't add to the playlist",
            RejectedAction.EditDetails or RejectedAction.RemoveRows or RejectedAction.MoveRows => "Couldn't update the playlist",
            RejectedAction.RedoRemove => "Couldn't redo",
            _ => "Couldn't undo",
        };
        EntityViewModel model = action == RejectedAction.Subscribe
            ? Loaded(
                Stub with { Artist = (_, _) => Task.FromResult(Artist()), Subscribe = (_, _) => throw Rejected(failure) },
                new EntityKind.Artist("UC1"))
            : Own(["a", "b", "c"], (request, _) => request == failingEdit ? Rejected(failure) : null);
        NewPlaylistDraft draft = (model.EditDraft ?? new NewPlaylistDraft()) with { Title = "Renamed" };

        switch (action)
        {
            case RejectedAction.Subscribe:
                model.ToggleSubscribed();
                break;
            case RejectedAction.AddSuggestion:
                model.Add(Song("x"));
                break;
            case RejectedAction.EditDetails:
                Assert.False(Result(model.EditDetailsAsync(draft)));
                break;
            case RejectedAction.RemoveRows:
                model.RemoveRows(["sb"]);
                break;
            case RejectedAction.MoveRows:
                model.MoveRows(["sc"], "sa");
                break;
            case RejectedAction.UndoRemove or RejectedAction.RedoRemove:
                model.RemoveRows(["sb"]);
                _context.Drain();
                Assert.True(_toasts.Toast?.HasUndo);
                Undo.Undo();
                if (action == RejectedAction.RedoRemove)
                {
                    _context.Drain();
                    Assert.Equal(3, _edits.Count);
                    Undo.Redo();
                }

                break;
            case RejectedAction.UndoMove:
                model.MoveRows(["sc"], "sa");
                _context.Drain();
                Undo.Undo();
                break;
            case RejectedAction.UndoDetails:
                Assert.True(Result(model.EditDetailsAsync(draft)));
                Undo.Undo();
                break;
        }

        _context.Drain();
        if (action != RejectedAction.Subscribe)
        {
            Assert.Equal(failingEdit, _edits.Count);
        }

        if (failure != RemoteFailure.SessionEnded)
        {
            Assert.Equal(message, _toasts.Message);
        }
        else if (failingEdit == 1)
        {
            Assert.Null(_toasts.Message);
        }
        else
        {
            Assert.NotEqual(message, _toasts.Message);
        }

        if (action is RejectedAction.RemoveRows or RejectedAction.MoveRows)
        {
            Assert.Equal(["a", "b", "c"], TrackIds(model));
        }

        if (action == RejectedAction.Subscribe)
        {
            Assert.False(Content(model)?.IsSubscribed);
        }
    }

    [Theory]
    [InlineData(RemoteFailure.SessionEnded)]
    [InlineData(RemoteFailure.Unauthorized)]
    public void AFailedUndoReloadsThePageOnlyWhenTheSessionSurvived(RemoteFailure failure)
    {
        EntityViewModel model = Own(["a", "b"], (request, _) => request == 2 ? Rejected(failure) : null);
        model.RemoveRows(["sb"]);
        _context.Drain();
        EntityLoadKey key = model.LoadKey;
        _toasts.Undo();
        _context.Drain();
        Assert.Equal(2, _edits.Count);
        Assert.Equal(failure == RemoteFailure.SessionEnded, model.LoadKey == key);
    }

    [Fact]
    public void EditDetailsSendsOnlyChangedFieldsAndUndoSendsThePreviousValues()
    {
        EntityViewModel model = Own(["a"]);
        NewPlaylistDraft draft = model.EditDraft! with { Title = "Renamed", Privacy = PlaylistPrivacy.Public };
        Assert.True(Result(model.EditDetailsAsync(draft)));
        Assert.Equal(
            [new PlaylistEdit.Rename("Renamed"), new PlaylistEdit.SetPrivacy(PlaylistPrivacy.Public)], Assert.Single(_edits));
        _toasts.Undo();
        _context.Drain();
        Assert.Equal(2, _edits.Count);
        Assert.Equal([new PlaylistEdit.Rename("Mine"), new PlaylistEdit.SetPrivacy(PlaylistPrivacy.Private)], _edits[1]);
    }

    [Fact]
    public void RemoveRowsIsOptimisticAndRollsBackOnFailure()
    {
        TaskCompletionSource<IReadOnlyList<AddedPlaylistRow>> answer = new();
        EntityViewModel model = Loaded(Lists(OwnPlaylist(["a", "b", "c"])) with { Edit = (_, _) => answer.Task });
        model.RemoveRows(["sb"]);
        Assert.Equal(["a", "c"], TrackIds(model));
        answer.SetException(Failure());
        _context.Drain();
        Assert.Equal(["a", "b", "c"], TrackIds(model));
        Assert.NotNull(_toasts.Message);
    }

    [Fact]
    public void RemoveUndoReAddsThenMovesEachRowBeforeItsSurvivingSuccessor()
    {
        EntityViewModel model = Own(["a", "b", "c", "d"]);
        model.RemoveRows(["sb", "sc"]);
        _context.Drain();
        Assert.True(_toasts.Toast?.HasUndo);
        _toasts.Undo();
        _context.Drain();
        Assert.Equal(3, _edits.Count);
        Assert.Equal([new PlaylistEdit.Move("nb", "sd"), new PlaylistEdit.Move("nc", "sd")], _edits[2]);
    }

    [Fact]
    public void RedoOfARemovalRemovesTheReAddedRowsByTheirNewIds()
    {
        EntityViewModel model = Own(["a", "b", "c"]);
        model.RemoveRows(["sb"]);
        _context.Drain();
        Assert.Equal("Remove from Playlist", Undo.UndoActionName);
        Undo.Undo();
        _context.Drain();
        Assert.Equal(3, _edits.Count);
        Assert.True(Undo.CanRedo);
        Undo.Redo();
        _context.Drain();
        Assert.Equal(4, _edits.Count);
        Assert.Equal([new PlaylistEdit.Remove(VideoId.Create("b"), "nb")], _edits[3]);
        Assert.True(Undo.CanUndo);
    }

    [Fact]
    public void AFailedUndoDropsTheOwnersEntries()
    {
        EntityViewModel model = Own(["a", "b", "c"], (_, edits) => edits[0] is PlaylistEdit.Add ? Failure() : null);
        model.RemoveRows(["sb"]);
        _context.Drain();
        Undo.Undo();
        _context.Drain();
        Assert.Equal("Couldn't undo", _toasts.Message);
        Assert.False(Undo.CanUndo);
        Assert.False(Undo.CanRedo);
    }

    [Fact]
    public void AnEditThatFinishesAfterLeavingThePageOffersNoUndo()
    {
        EntityViewModel model = Own(["a", "b"]);
        model.IsOnScreen = false;
        model.RemoveRows(["sb"]);
        _context.Drain();
        Assert.Equal("Removed from the playlist", _toasts.Message);
        Assert.False(_toasts.Toast?.HasUndo);
    }

    [Fact]
    public void UndoAfterTheModelIsRetiredSendsNothing()
    {
        EntityViewModel model = Own(["a", "b"]);
        model.RemoveRows(["sb"]);
        _context.Drain();
        Assert.True(_toasts.Toast?.HasUndo);
        model.CancelInFlight();
        _toasts.Undo();
        _context.Drain();
        Assert.Single(_edits);
    }

    [Fact]
    public void UndoOfADetailsEditAfterTheModelIsRetiredSendsNothing()
    {
        EntityViewModel model = Own(["a"]);
        Assert.True(Result(model.EditDetailsAsync(model.EditDraft! with { Title = "Renamed" })));
        model.CancelInFlight();
        _toasts.Undo();
        _context.Drain();
        Assert.Single(_edits);
    }

    [Fact]
    public void UndoOfAMoveAfterTheModelIsRetiredLeavesTheOrder()
    {
        EntityViewModel model = Own(["a", "b", "c"]);
        model.MoveRows(["sc"], "sa");
        _context.Drain();
        Assert.True(_toasts.Toast?.HasUndo);
        model.CancelInFlight();
        _toasts.Undo();
        _context.Drain();
        Assert.Equal(["c", "a", "b"], TrackIds(model));
    }

    [Fact]
    public void MoveRowReordersOptimisticallyAndRollsBack()
    {
        TaskCompletionSource<IReadOnlyList<AddedPlaylistRow>> answer = new();
        EntityViewModel model = Loaded(Lists(OwnPlaylist(["a", "b", "c"])) with { Edit = (_, _) => answer.Task });
        model.MoveRows(["sc"], "sa");
        Assert.Equal(["c", "a", "b"], TrackIds(model));
        answer.SetException(Failure());
        _context.Drain();
        Assert.Equal(["a", "b", "c"], TrackIds(model));
    }

    [Fact]
    public void AFailedRemoveKeepsARowAddedMeanwhile()
    {
        TaskCompletionSource<IReadOnlyList<AddedPlaylistRow>> removal = new();
        EntityViewModel model = WithSuggestions(
            OwnPlaylist(["a", "b"], "s1"), ["x"], (_, edits) => edits[0] is PlaylistEdit.Add ? AddedRows(edits, "s") : removal.Task);
        model.RemoveRows(["sb"]);
        model.Add(Song("x"));
        _context.Drain();
        Assert.Equal(["a", "x"], TrackIds(model));
        removal.SetException(Failure());
        _context.Drain();
        Assert.Equal("Couldn't update the playlist", _toasts.Message);
        Assert.Equal(["a", "b", "x"], TrackIds(model));
    }

    [Fact]
    public void GuestOrNonOwnerCannotEdit()
    {
        EntityViewModel model = Loaded(Lists(Playlist()));
        Assert.False(model.CanEdit);
        model.RemoveRows(["a"]);
        Assert.Equal(["a", "b"], TrackIds(model));
    }
}
