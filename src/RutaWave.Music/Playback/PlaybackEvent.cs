using RutaWave.Music.SharedKernel;

namespace RutaWave.Music.Playback;

public abstract record PlaybackEvent
{
    private PlaybackEvent() { }

    public sealed record Ready : PlaybackEvent;
    public sealed record SongChanged(SongInfo Song) : PlaybackEvent;
    public sealed record PlaybackChanged(bool IsPaused, double Elapsed) : PlaybackEvent;
    public sealed record TimeChanged(double Elapsed) : PlaybackEvent;

    /// <summary><paramref name="Volume"/> is 0…1.</summary>
    public sealed record VolumeChanged(double Volume, bool IsMuted) : PlaybackEvent;

    public sealed record LikeChanged(LikeStatus Like) : PlaybackEvent;
    public sealed record RepeatChanged(RepeatMode Mode) : PlaybackEvent;
    public sealed record ShuffleChanged(bool IsShuffled) : PlaybackEvent;
    public sealed record QueueChanged(EquatableList<QueueEntry> Queue) : PlaybackEvent;
    public sealed record AdChanged(bool IsAd) : PlaybackEvent;

    /// <summary>Windows only: the macOS views observe the player itself, here every change a view shows is an event.</summary>
    public sealed record BufferingChanged(bool IsBuffering) : PlaybackEvent;
#pragma warning disable CA1716 // Preserves the macOS/Swift PlaybackEvent.error case name.
    public sealed record Error(PlayerError PlayerError) : PlaybackEvent;
#pragma warning restore CA1716
    public sealed record Stopped : PlaybackEvent;

    /// <summary>A Now Playing control (media keys, SMTC, headphones) asked for this command.</summary>
    public sealed record RemoteCommand(PlayerCommand Command) : PlaybackEvent;
}
