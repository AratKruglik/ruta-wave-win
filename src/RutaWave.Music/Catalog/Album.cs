using RutaWave.Music.SharedKernel;

namespace RutaWave.Music.Catalog;

public sealed record Album(
    string BrowseId,
    string Title,
    string? Subtitle = null,
    EquatableList<ItemRef> Artists = default,
    Uri? ThumbnailUrl = null,
    bool IsExplicit = false,
    WatchTarget? PlayTarget = null,
    string? Params = null);
