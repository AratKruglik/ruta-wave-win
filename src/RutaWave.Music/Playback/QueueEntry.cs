using RutaWave.Music.SharedKernel;

namespace RutaWave.Music.Playback;

public sealed record QueueEntry(
    VideoId VideoId,
    string Title,
    string Artist,
    Uri? ArtworkUrl,
    double Duration,
    bool IsCurrent,
    /// <summary>
    /// The page's id for this row; queue edits send it so the page can refuse a row that moved.
    /// </summary>
    string? PlaylistSetVideoId = null);
