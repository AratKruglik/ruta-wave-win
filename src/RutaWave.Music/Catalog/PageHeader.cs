using RutaWave.Music.SharedKernel;

namespace RutaWave.Music.Catalog;

/// <summary>
/// The header shared by album, playlist and podcast pages.
/// </summary>
public sealed record PageHeader(
    string Title,
    string? Subtitle = null,
    string? SecondSubtitle = null,
    string? Description = null,
    Uri? ThumbnailUrl = null,
    EquatableList<ItemRef> Artists = default,
    WatchTarget? Play = null,
    WatchTarget? Shuffle = null,
    WatchTarget? Radio = null,
    bool IsExplicit = false,
    bool IsSaved = false);
