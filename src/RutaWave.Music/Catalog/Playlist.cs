namespace RutaWave.Music.Catalog;

/// <summary>
/// <paramref name="BrowseId"/> is <c>VL…</c> (or <c>RD…</c> for radio cards).
/// </summary>
public sealed record Playlist(
    string BrowseId,
    string Title,
    string? Subtitle = null,
    Uri? ThumbnailUrl = null,
    WatchTarget? PlayTarget = null);
