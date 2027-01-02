using CommunityToolkit.Mvvm.ComponentModel;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Theme;

namespace RutaWave.Presentation.Shell;

/// <summary>One toast at a time, and the undo entries its actions leave behind. Created and used on the UI thread.</summary>
public sealed class ToastCenter : ObservableObject
{
    private readonly TimeProvider _timeProvider;
    private Action? _cancelTimer;
    private Func<Task>? _pendingCommit;
    private bool _isHeld;

    public ToastCenter(TimeProvider? timeProvider = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
        UndoHistory = new UndoHistory(entry =>
        {
            if (Toast?.Entry == entry)
            {
                Hide();
            }
        });
    }

    public UndoHistory UndoHistory { get; }

    public Toast? Toast
    {
        get;
        private set
        {
            if (SetProperty(ref field, value))
            {
                OnPropertyChanged(nameof(Message));
            }
        }
    }

    public string? Message => Toast?.Message;

    public bool HasPendingCommit => _pendingCommit is not null;

    /// <summary>Bumped by <see cref="Reset"/>. A request that awaits captures it first, and stays silent if an account change came in between.</summary>
    public int Epoch { get; private set; }

    /// <summary>The running countdown; <see langword="null"/> while the toast is held or gone.</summary>
    internal Task? Dismissal { get; private set; }

    public void Show(string message)
    {
        RunPendingCommit();
        Present(new Toast(message));
    }

    /// <summary>Silent when the session ended: the sign-in dialog explains the failure.</summary>
    public void ShowFailure(string message, Exception? error)
    {
        if (error?.GetRemoteFailure() != RemoteFailure.SessionEnded)
        {
            Show(message);
        }
    }

    /// <summary>
    /// A newer toast hides the older one's Undo button, but the older entry stays on the stack.
    /// With <paramref name="commit"/>, the change is only pending while the toast shows: it runs when the toast closes
    /// any way but Undo or <see cref="Reset"/>, including replacement by another toast. Once committed the change leaves
    /// the undo stack, so Ctrl+Z can never claim to undo what was already sent. It handles its own failures.
    /// </summary>
    public void Show(string message, string undoName, object owner, UndoStep undo, Func<Task>? commit = null)
    {
        // Before the new entry is registered: committing forgets every entry of its owner.
        RunPendingCommit();
        int entry = UndoHistory.Push(undoName, owner, undo);
        _pendingCommit = commit is null
            ? null
            : () =>
            {
                UndoHistory.RemoveAll(owner);
                return commit();
            };
        Present(new Toast(message, entry, owner));
    }

    /// <summary>Closes the toast and awaits its commit, for quitting while a removal is still pending.</summary>
    public Task CommitNowAsync()
    {
        Func<Task>? commit = _pendingCommit;
        Hide();
        return commit?.Invoke() ?? Task.CompletedTask;
    }

    /// <summary><see cref="CommitNowAsync"/>, but a silent server cannot hold the app open longer than <paramref name="limit"/>.</summary>
    public Task CommitBeforeExitAsync(TimeSpan limit)
    {
        Task commit = CommitNowAsync();
        return commit.IsCompleted ? commit : Task.WhenAny(commit, Task.Delay(limit, _timeProvider));
    }

    /// <summary>Pointer or keyboard focus on the toast pauses dismissal; releasing restarts the full duration.</summary>
    public void SetHeld(bool held)
    {
        _isHeld = held;
        ScheduleDismissal();
    }

    /// <summary>The toast button: undoes through the stack, so Redo names the action and the entry cannot be undone twice.</summary>
    public void Undo()
    {
        if (Toast is { HasUndo: true })
        {
            // A toast with a button always stands for the newest entry: a newer one would have replaced it.
            Hide();
            UndoHistory.Undo();
        }
    }

    /// <summary>Forgets the undo entries of one owner, such as a playlist page that is gone.</summary>
    public void DropUndo(object owner)
    {
        UndoHistory.RemoveAll(owner);
        if (Toast is { } toast && ReferenceEquals(toast.Owner, owner))
        {
            Present(new Toast(toast.Message));
        }
    }

    public void Hide()
    {
        CancelDismissal();
        _pendingCommit = null;
        Toast = null;
    }

    /// <summary>A new account: nothing of the old one may be undone.</summary>
    public void Reset()
    {
        Hide();
        UndoHistory.Clear();
        Epoch++;
    }

    private void RunPendingCommit()
    {
        Func<Task>? commit = _pendingCommit;
        _pendingCommit = null;
        _ = commit?.Invoke();
    }

    private void Present(Toast toast)
    {
        Toast = toast;
        ScheduleDismissal();
    }

    private void CancelDismissal()
    {
        _cancelTimer?.Invoke();
        _cancelTimer = null;
        Dismissal = null;
    }

    private void ScheduleDismissal()
    {
        CancelDismissal();
        if (Toast is not { } toast || _isHeld)
        {
            return;
        }

        Dismissal = DismissAfterAsync(
            TimeSpan.FromSeconds(toast.HasUndo ? MotionTokens.ToastActionSeconds : MotionTokens.ToastSeconds));
    }

    private async Task DismissAfterAsync(TimeSpan duration)
    {
        using CancellationTokenSource timer = new();
        _cancelTimer = timer.Cancel;
        // Resumes on the UI thread through its synchronisation context.
        await Task.Delay(duration, _timeProvider, timer.Token).ConfigureAwait(
            ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
        if (!timer.IsCancellationRequested)
        {
            // Hides first, so a failure toast of the commit is not hidden with this one.
            _ = CommitNowAsync();
        }
    }
}
