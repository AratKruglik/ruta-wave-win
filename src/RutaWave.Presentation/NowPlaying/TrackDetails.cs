using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;

namespace RutaWave.Presentation.NowPlaying;

/// <summary>What the <c>next</c> response adds to the playing track.</summary>
public sealed record TrackDetails(
    VideoId VideoId,
    EquatableList<ItemRef> Artists,
    ItemRef? Album,
    bool IsVideo,
    string? LyricsBrowseId,
    string? RelatedBrowseId,
    Rating? Rating = null);
