using RutaWave.Music.SharedKernel;

namespace RutaWave.Music.Playback;

public abstract record PlayerCommand
{
    private PlayerCommand() { }

    public sealed record Play : PlayerCommand;
    public sealed record Pause : PlayerCommand;
    public sealed record TogglePlay : PlayerCommand;
#pragma warning disable CA1716 // Preserves the macOS/Swift PlayerCommand.next case name.
    public sealed record Next : PlayerCommand;
#pragma warning restore CA1716
    public sealed record Previous : PlayerCommand;
    public sealed record Seek(double To) : PlayerCommand;

    /// <summary>Distinct from <see cref="Seek"/> for parity with Swift.</summary>
    public sealed record Skip(double By) : PlayerCommand;

    /// <summary>0…1, clamped. NaN and infinity are refused.</summary>
    public sealed record SetVolume(double Level) : PlayerCommand;

    public sealed record ToggleMute : PlayerCommand;
    public sealed record Mute : PlayerCommand;
    public sealed record Unmute : PlayerCommand;
    public sealed record ToggleShuffle : PlayerCommand;
    public sealed record CycleRepeat : PlayerCommand;

    /// <summary>Signed-in only: sent as a rating request, never through the page.</summary>
    public sealed record SetLike(LikeStatus Status) : PlayerCommand;

    /// <summary>An index refers to a position in the last <see cref="PlaybackEvent.QueueChanged"/>.</summary>
    public sealed record PlayQueueItem(int Index) : PlayerCommand;

    public sealed record Enqueue(EquatableList<VideoId> VideoIds, bool PlayNext) : PlayerCommand;
    public sealed record RemoveQueueItem(int Index) : PlayerCommand;
    public sealed record MoveQueueItem(int From, int To) : PlayerCommand;
    public sealed record Load(VideoId VideoId, PlaylistId? PlaylistId) : PlayerCommand;

    /// <summary>Loads a track and holds it paused at <paramref name="At"/> seconds, for bringing back the last session at launch.</summary>
#pragma warning disable CA1716 // Preserves the macOS/Swift PlayerCommand.resume case name.
    public sealed record Resume(VideoId VideoId, PlaylistId? PlaylistId, double At) : PlayerCommand;
#pragma warning restore CA1716

    /// <summary>Reloads the current target after a network outage, keeping position and queue. Does nothing without a target.</summary>
    public sealed record Recover : PlayerCommand;
}
