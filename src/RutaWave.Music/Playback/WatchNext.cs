using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;

namespace RutaWave.Music.Playback;

/// <summary>
/// The Up next queue is for the initial display and chip switching. The bridge stays the source of truth for the live queue.
/// </summary>
public sealed record WatchNext(
    Page<QueueItem> Queue,
    WatchTarget? Automix,
    EquatableList<Chip> Chips,
    string? PlayingFrom,
    string? PlaylistId,
    /// <summary><see langword="null"/> when the Lyrics tab is <c>unselectable</c>.</summary>
    string? LyricsBrowseId,
    string? RelatedBrowseId,
    /// <summary>
    /// The player overlay's rating of <see cref="RatedVideoId"/>, the video the server served, which can differ from the one requested.
    /// </summary>
    Rating? Rating = null,
    VideoId? RatedVideoId = null);
