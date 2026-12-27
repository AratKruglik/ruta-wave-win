using RutaWave.Music.Catalog;

namespace RutaWave.Music.Playback;

public sealed record QueueItem(
    Track Song,
    bool IsCurrent,
    /// <summary>
    /// The other version of the track (video for a song or the reverse). Only present for signed-in callers in practice.
    /// </summary>
    Track? Counterpart);
