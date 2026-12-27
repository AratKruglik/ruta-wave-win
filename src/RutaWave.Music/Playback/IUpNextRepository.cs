using RutaWave.Music.Catalog;

namespace RutaWave.Music.Playback;

/// <summary>
/// The details the player page and the Up next panel show beside the live queue.
/// </summary>
public interface IUpNextRepository
{
    Task<WatchNext> WatchNextAsync(WatchTarget target, CancellationToken cancellationToken = default);
}
