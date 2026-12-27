using RutaWave.Music.SharedKernel;

namespace RutaWave.Music.Catalog;

/// <summary>
/// The target of a <c>watchEndpoint</c> or <c>watchPlaylistEndpoint</c>. It starts playback and is the input of the up-next queue.
/// </summary>
public sealed record WatchTarget(
    VideoId? VideoId = null,
    PlaylistId? PlaylistId = null,
    string? Params = null);
