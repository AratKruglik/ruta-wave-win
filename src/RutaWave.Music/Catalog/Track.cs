using RutaWave.Music.SharedKernel;

namespace RutaWave.Music.Catalog;

public sealed record Track(
    VideoId VideoId,
    string Title,
    PlaylistId? PlaylistId = null,
    string? Subtitle = null,
    EquatableList<ItemRef> Artists = default,
    ItemRef? Album = null,
    TimeSpan? Duration = null,
    Uri? ThumbnailUrl = null,
    bool IsExplicit = false,
    bool IsVideo = false,
    ChartRank? Rank = null,
    bool IsAvailable = true,
    string? PlaylistSetVideoId = null,
    Rating? Rating = null)
{
    /// <summary>For a row the add-to-playlist response just created.</summary>
    public Track WithPlaylistSetVideoId(string setVideoId) =>
        this with { PlaylistSetVideoId = setVideoId };
}
