using RutaWave.Music.SharedKernel;

namespace RutaWave.Music.Playback;

/// <summary>
/// What the user should hear about. <c>Undo</c> reverses the change it comes with.
/// </summary>
public abstract record PlaybackNotice
{
    private PlaybackNotice() { }

    public sealed record CannotPlay : PlaybackNotice;
    public sealed record CannotEnqueue : PlaybackNotice;

    /// <summary><paramref name="Added"/> is smaller than <paramref name="Total"/> when the batch was over the request limit.</summary>
    public sealed record Enqueued(bool PlayNext, int Added, int Total, UndoStep Undo) : PlaybackNotice;

    public sealed record Removed(int Count) : PlaybackNotice;
    public sealed record RemovedOne(UndoStep Undo) : PlaybackNotice;
    public sealed record Moved(UndoStep Undo) : PlaybackNotice;
}
