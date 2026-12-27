using RutaWave.Music.SharedKernel;

namespace RutaWave.Music.Catalog;

/// <summary>
/// A podcast episode. It only appears on podcast surfaces: playlists, Liked music, History and Up next never hold one.
/// </summary>
public sealed record Episode(
    VideoId VideoId,
    string Title,
    string? Subtitle = null,
    ItemRef? Podcast = null,
    string? Description = null,
    string? DurationText = null,
    Uri? ThumbnailUrl = null,
    int? PlayedPercent = null,
    bool IsAvailable = true)
{
    /// <summary><c>MPED&lt;videoId&gt;</c> to the video id; <see langword="null"/> for any other id.</summary>
    public static VideoId? VideoIdFromBrowseId(string browseId) =>
        browseId.StartsWith("MPED", StringComparison.Ordinal) &&
        SharedKernel.VideoId.TryCreate(browseId[4..], out VideoId id)
            ? id
            : null;
}
