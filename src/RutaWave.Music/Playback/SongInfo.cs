using RutaWave.Music.SharedKernel;

namespace RutaWave.Music.Playback;

public sealed record SongInfo(
    VideoId VideoId,
    string Title,
    string Artist,
    double Duration,
    Uri Url,
    string? Album = null,
    Uri? ArtworkUrl = null,
    double Elapsed = 0,
    bool IsPaused = false,
    PlaylistId? PlaylistId = null);
