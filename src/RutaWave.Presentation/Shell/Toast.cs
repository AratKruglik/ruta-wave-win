namespace RutaWave.Presentation.Shell;

/// <summary>What the toast shows. A class, so the same message shown twice is two toasts.</summary>
public sealed class Toast
{
    internal Toast(string message, int? entry = null, object? owner = null)
    {
        Message = message;
        Entry = entry;
        Owner = owner;
    }

    public string Message { get; }

    public bool HasUndo => Entry is not null;

    /// <summary>The <see cref="UndoHistory"/> entry the Undo button stands for.</summary>
    internal int? Entry { get; }

    internal object? Owner { get; }
}
