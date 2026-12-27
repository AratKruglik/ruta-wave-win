namespace RutaWave.Music.Playback;

/// <summary>
/// The player the app drives. The queue and the current track belong to the player; this is their mirror.
/// </summary>
public interface IPlayerPort
{
    SongInfo? Song { get; }
    double Elapsed { get; }
    bool IsPaused { get; }
    bool IsReady { get; }
    bool IsBuffering { get; }
    bool IsAd { get; }
    double Volume { get; }
    bool IsMuted { get; }
#pragma warning disable CA1716 // Preserves the macOS/Swift PlayerPort property name.
    LikeStatus Like { get; }
#pragma warning restore CA1716
    RepeatMode RepeatMode { get; }
    bool IsShuffled { get; }
    IReadOnlyList<QueueEntry> Queue { get; }
    void Send(PlayerCommand command);
    IAsyncEnumerable<PlaybackEvent> Events(CancellationToken cancellationToken = default);
}
