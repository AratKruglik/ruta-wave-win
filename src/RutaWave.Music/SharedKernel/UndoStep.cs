namespace RutaWave.Music.SharedKernel;

/// <summary>
/// Reverses a change and returns the step that reverses it again; <see langword="null"/> when nothing changed.
/// </summary>
public sealed class UndoStep(Func<UndoStep?> run)
{
    public UndoStep? Run() => run();
}
