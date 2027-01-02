using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Shell;
using RutaWave.Presentation.Theme;
using Xunit;

namespace RutaWave.Presentation.Tests.Shell;

public sealed class ToastCenterTests
{
    private static readonly TimeSpan PlainDuration = TimeSpan.FromSeconds(MotionTokens.ToastSeconds);
    private static readonly TimeSpan ActionDuration = TimeSpan.FromSeconds(MotionTokens.ToastActionSeconds);
    private static readonly TimeSpan Instant = TimeSpan.FromMilliseconds(1);

    private readonly object _owner = new();
    private readonly List<string> _runs = [];
    private readonly ManualTimeProvider _time = new();
    private readonly ToastCenter _center;
    private readonly UndoHistory _history;
    private int _commits;

    public ToastCenterTests()
    {
        _center = new ToastCenter(_time);
        _history = _center.UndoHistory;
    }

    private static UndoStep Nothing => new(() => null);

    private UndoStep Step(string name, UndoStep? redo = null) => new(() =>
    {
        _runs.Add(name);
        return redo;
    });

    private void Pending(string message = "Done") => _center.Show(message, "Remove", _owner, Nothing, () =>
    {
        _commits++;
        return Task.CompletedTask;
    });

    /// <summary>Passes the time and lets a dismissal that fell due finish.</summary>
    private async Task Pass(TimeSpan time)
    {
        Task? dismissal = _center.Dismissal;
        _time.Advance(time);
        if (dismissal is not null && _time.ActiveTimers == 0)
        {
            await dismissal;
        }
    }

    [Fact]
    public async Task ActionToastLastsAtLeastSixSeconds()
    {
        _center.Show("Done", "Action", _owner, Nothing);
        await Pass(ActionDuration - Instant);
        Assert.NotNull(_center.Toast);
        await Pass(Instant);
        Assert.Null(_center.Toast);

        _center.Show("Plain");
        await Pass(PlainDuration - Instant);
        Assert.NotNull(_center.Toast);
        await Pass(Instant);
        Assert.Null(_center.Toast);
        Assert.True(ActionDuration >= TimeSpan.FromSeconds(6));
    }

    [Fact]
    public async Task HeldToastSurvivesUntilReleased()
    {
        _center.Show("Done", "Action", _owner, Nothing);
        await Pass(ActionDuration - Instant);
        _center.SetHeld(true);
        await Pass(TimeSpan.FromMinutes(1));
        Assert.NotNull(_center.Toast);
        _center.SetHeld(false);
        await Pass(ActionDuration - Instant);
        Assert.NotNull(_center.Toast);
        await Pass(Instant);
        Assert.Null(_center.Toast);
    }

    [Fact]
    public void ToastShownWhileHeldStartsNoTimer()
    {
        _center.SetHeld(true);
        _center.Show("Done", "Action", _owner, Nothing);
        Assert.NotNull(_center.Toast);
        Assert.Null(_center.Dismissal);
        Assert.Equal(0, _time.ActiveTimers);
    }

    [Fact]
    public async Task ReplacementCancelsOlderTimer()
    {
        _center.Show("First");
        Task first = _center.Dismissal!;
        _center.Show("Second", "Action", _owner, Nothing);
        await first;
        Assert.Equal(1, _time.ActiveTimers);
        await Pass(PlainDuration);
        Assert.Equal("Second", _center.Message);
    }

    /// <summary>macOS runs this without a window <c>UndoManager</c>; here the stack is always there and the button still works once.</summary>
    [Fact]
    public void UndoWithoutAManagerRunsOnceAndDismisses()
    {
        _center.Show("Done", "Action", _owner, Step("a"));
        _center.Undo();
        _center.Undo();
        Assert.Equal(["a"], _runs);
        Assert.Null(_center.Toast);
    }

    [Fact]
    public void ReplacementKeepsTheOlderEntryOnTheStack()
    {
        _center.Show("First", "First action", _owner, Step("first"));
        _center.Show("Second");
        _center.Undo();
        Assert.Empty(_runs);
        Assert.NotNull(_center.Message);
        Assert.Equal("First action", _history.UndoActionName);
        _history.Undo();
        Assert.Equal(["first"], _runs);
    }

    [Fact]
    public void RegistrationNamesTheAction()
    {
        _center.Show("Done", "Move in Queue", _owner, Nothing);
        Assert.True(_history.CanUndo);
        Assert.Equal("Move in Queue", _history.UndoActionName);
    }

    [Fact]
    public void ManagerUndoRunsTheStepHidesTheToastAndOffersRedo()
    {
        _center.Show("Done", "Move in Queue", _owner, Step("undo", Step("redo", Step("undo again"))));
        _history.Undo();
        Assert.Equal(["undo"], _runs);
        Assert.Null(_center.Toast);
        Assert.True(_history.CanRedo && !_history.CanUndo);
        Assert.Equal("Move in Queue", _history.RedoActionName);
        _history.Redo();
        Assert.Equal(["undo", "redo"], _runs);
        Assert.True(_history.CanUndo && !_history.CanRedo);
        _history.Undo();
        Assert.Equal(["undo", "redo", "undo again"], _runs);
    }

    [Fact]
    public void ToastButtonUndoesThroughTheManagerOnce()
    {
        _center.Show("Done", "Action", _owner, Step("undo", Step("redo")));
        _center.Undo();
        _center.Undo();
        Assert.Equal(["undo"], _runs);
        Assert.True(!_history.CanUndo && _history.CanRedo);
        Assert.Null(_center.Toast);
    }

    [Fact]
    public async Task CommitRunsOnceWhenTheToastTimesOut()
    {
        Pending();
        await Pass(ActionDuration - Instant);
        Assert.Equal(0, _commits);
        await Pass(Instant);
        Assert.Equal(1, _commits);
        Assert.Null(_center.Toast);
        Assert.False(_history.CanUndo);
    }

    [Fact]
    public void CommitRunsWhenAnotherToastReplacesIt()
    {
        Pending();
        _center.Show("Other");
        Assert.Equal(1, _commits);
    }

    [Fact]
    public void CommitIsDroppedByUndoAndReset()
    {
        Pending("One");
        _center.Undo();
        Pending("Two");
        _history.Undo();
        Pending("Three");
        _center.Reset();
        _center.Show("Four");
        Assert.Equal(0, _commits);
    }

    [Fact]
    public async Task ACommittedChangeLeavesTheUndoHistoryButOthersStay()
    {
        _center.Show("Other", "Keep", new object(), Nothing);
        Pending();
        Assert.Equal("Remove", _history.UndoActionName);
        await _center.CommitNowAsync();
        Assert.Equal("Keep", _history.UndoActionName);
    }

    [Fact]
    public async Task CommitNowAwaitsTheCommitAndClearsTheToast()
    {
        TaskCompletionSource sent = new();
        _center.Show("Done", "Remove", _owner, Nothing, () => sent.Task);
        Assert.True(_center.HasPendingCommit);
        Task commit = _center.CommitNowAsync();
        Assert.Null(_center.Toast);
        Assert.False(_center.HasPendingCommit);
        Assert.False(commit.IsCompleted);
        sent.SetResult();
        await commit;
    }

    [Fact]
    public void AStepThatDidNothingLeavesNoRedo()
    {
        _center.Show("Done", "Action", _owner, Nothing);
        _history.Undo();
        Assert.True(!_history.CanRedo && !_history.CanUndo);
    }

    [Fact]
    public async Task DropUndoRemovesOnlyThatOwnerAndStripsItsToast()
    {
        _center.Show("Other", "Keep", new object(), Step("keep"));
        _center.Show("Mine", "Drop", _owner, Step("drop"));
        _center.DropUndo(_owner);
        Assert.False(_center.Toast!.HasUndo);
        _center.Undo();
        Assert.Empty(_runs);
        Assert.Equal("Keep", _history.UndoActionName);
        await Pass(PlainDuration);
        Assert.Null(_center.Toast);
    }

    [Fact]
    public void ResetClearsTheStackAndTheToast()
    {
        int epoch = _center.Epoch;
        _center.Show("Done", "Action", _owner, Step("a"));
        _center.Reset();
        _center.Undo();
        Assert.Empty(_runs);
        Assert.False(_history.CanUndo);
        Assert.Null(_center.Toast);
        Assert.Equal(epoch + 1, _center.Epoch);
    }

    [Fact]
    public void SeveralEntriesUndoNewestFirstAndANewActionClearsRedo()
    {
        _center.Show("One", "One", _owner, Step("one", Step("redo one")));
        _center.Show("Two", "Two", _owner, Step("two", Step("redo two")));
        _history.Undo();
        _history.Undo();
        Assert.Equal(["two", "one"], _runs);
        Assert.True(_history.CanRedo);
        _center.Show("Three", "Three", _owner, Step("three"));
        Assert.False(_history.CanRedo);
        Assert.Equal("Three", _history.UndoActionName);
    }

    [Fact]
    public void UndoneEntryStaysOffTheStackAfterItsToastButtonWasStripped()
    {
        _center.Show("One", "One", _owner, Step("one"));
        _center.Show("Two", "Two", _owner, Step("two"));
        _center.Undo();
        Assert.Equal(["two"], _runs);
        Assert.Equal("One", _history.UndoActionName);
    }

    /// <summary>The older removal is committed before the newer one is registered, so the newer one keeps its Undo.</summary>
    [Fact]
    public void ASecondPendingChangeOfTheSameOwnerCanStillBeUndone()
    {
        Pending("One");
        _center.Show("Two", "Remove", _owner, Step("two"), () => Task.CompletedTask);
        Assert.Equal(1, _commits);
        _center.Undo();
        Assert.Equal(["two"], _runs);
        Assert.False(_history.CanUndo);
    }

    [Fact]
    public async Task AFailureReportedByATimedOutCommitStaysOnScreen()
    {
        _center.Show("Done", "Remove", _owner, Nothing, () =>
        {
            _center.ShowFailure("Failed", null);
            return Task.CompletedTask;
        });
        await Pass(ActionDuration);
        Assert.Equal("Failed", _center.Message);
    }

    [Fact]
    public void AnEndedSessionShowsNoFailureToast()
    {
        _center.ShowFailure("Failed", new SessionEndedException());
        Assert.Null(_center.Toast);
        _center.ShowFailure("Failed", new InvalidOperationException());
        Assert.Equal("Failed", _center.Message);
        _center.Hide();
        _center.ShowFailure("Failed", null);
        Assert.Equal("Failed", _center.Message);
    }

    [Fact]
    public void TheSameMessageTwiceIsAnnouncedTwice()
    {
        int changes = 0;
        _center.PropertyChanged += (_, e) => changes += e.PropertyName == nameof(ToastCenter.Toast) ? 1 : 0;
        _center.Show("Added to queue");
        _center.Show("Added to queue");
        Assert.Equal(2, changes);
    }

    [Fact]
    public void TheHistoryAnnouncesWhatItOffers()
    {
        List<string?> names = [];
        _history.PropertyChanged += (_, e) => names.Add(e.PropertyName);
        _center.Show("Done", "Action", _owner, Step("undo", Nothing));
        _history.Undo();
        Assert.Contains(nameof(UndoHistory.CanUndo), names);
        Assert.Contains(nameof(UndoHistory.UndoActionName), names);
        Assert.Contains(nameof(UndoHistory.CanRedo), names);
        Assert.Contains(nameof(UndoHistory.RedoActionName), names);
    }

    private sealed class SessionEndedException : Exception, IClassifiedFailure
    {
        public RemoteFailure RemoteFailure => RemoteFailure.SessionEnded;
    }

    [Fact]
    public async Task ExitWaitsForThePendingCommit()
    {
        TaskCompletionSource answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _center.Show("Done", "Remove", _owner, Nothing, () => answer.Task);
        Task exit = _center.CommitBeforeExitAsync(TimeSpan.FromSeconds(2));
        Assert.False(exit.IsCompleted);
        answer.SetResult();
        await exit;
        Assert.False(_center.HasPendingCommit);
    }

    [Fact]
    public async Task ExitDoesNotWaitForeverForAServerThatIsSilent()
    {
        _center.Show("Done", "Remove", _owner, Nothing, () => new TaskCompletionSource().Task);
        Task exit = _center.CommitBeforeExitAsync(TimeSpan.FromSeconds(2));
        _time.Advance(TimeSpan.FromSeconds(1.9));
        Assert.False(exit.IsCompleted);
        _time.Advance(TimeSpan.FromSeconds(0.1));
        await exit;
    }

    [Fact]
    public void ExitWithNothingPendingIsImmediate() => Assert.True(_center.CommitBeforeExitAsync(TimeSpan.FromSeconds(2)).IsCompleted);
}
