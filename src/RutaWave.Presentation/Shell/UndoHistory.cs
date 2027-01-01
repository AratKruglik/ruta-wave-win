using CommunityToolkit.Mvvm.ComponentModel;
using RutaWave.Music.SharedKernel;

namespace RutaWave.Presentation.Shell;

/// <summary>
/// Ctrl+Z and Ctrl+Y for toast actions, where macOS uses the window's <c>UndoManager</c>. Used on the UI thread.
/// </summary>
public sealed class UndoHistory : ObservableObject
{
    private sealed record Entry(int Id, string Name, object Owner, UndoStep Step);

    private readonly List<Entry> _undo = [];
    private readonly List<Entry> _redo = [];
    private readonly Action<int> _onUse;
    private int _lastId;

    /// <param name="onUse">Told which entry is about to run.</param>
    internal UndoHistory(Action<int> onUse) => _onUse = onUse;

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    public string? UndoActionName => _undo.LastOrDefault()?.Name;

    public string? RedoActionName => _redo.LastOrDefault()?.Name;

    public void Undo() => Use(_undo, _redo);

    public void Redo() => Use(_redo, _undo);

    /// <summary>Registers a new action, which makes the undone ones impossible to redo.</summary>
    internal int Push(string name, object owner, UndoStep step)
    {
        _redo.Clear();
        _undo.Add(new Entry(++_lastId, name, owner, step));
        Announce();
        return _lastId;
    }

    internal void RemoveAll(object owner)
    {
        _undo.RemoveAll(entry => ReferenceEquals(entry.Owner, owner));
        _redo.RemoveAll(entry => ReferenceEquals(entry.Owner, owner));
        Announce();
    }

    internal void Clear()
    {
        _undo.Clear();
        _redo.Clear();
        Announce();
    }

    private void Use(List<Entry> from, List<Entry> to)
    {
        if (from.Count == 0)
        {
            return;
        }

        Entry entry = from[^1];
        from.RemoveAt(from.Count - 1);
        _onUse(entry.Id);
        if (entry.Step.Run() is { } inverse)
        {
            to.Add(new Entry(++_lastId, entry.Name, entry.Owner, inverse));
        }

        Announce();
    }

    private void Announce()
    {
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
        OnPropertyChanged(nameof(UndoActionName));
        OnPropertyChanged(nameof(RedoActionName));
    }
}
