using RutaWave.Music.Catalog;
using RutaWave.Music.Library;
using RutaWave.Music.SharedKernel;

namespace RutaWave.Presentation.Entity;

/// <param name="Save">Playlist id (an album passes its audio playlist's), then save or remove.</param>
/// <param name="Subscribe">The channel id, never the page's browse id, then subscribe or unsubscribe.</param>
/// <param name="Edit">Playlist id, then all edits in one request. The result lists the rows an add created.</param>
public sealed record EntityLoader(
    Func<BrowseTarget, CancellationToken, Task<AlbumPage>> Album,
    Func<string, CancellationToken, Task<ArtistPage>> Artist,
    Func<string, CancellationToken, Task<PlaylistPage>> Playlist,
    Func<string, CancellationToken, Task<PodcastPage>> Podcast,
    Func<string, CancellationToken, Task<Page<Episode>>> MoreEpisodes,
    Func<string, CancellationToken, Task<Page<Track>>> MoreTracks,
    Func<string, CancellationToken, Task<Page<Shelf>>> Sections,
    Func<string, bool, Task> Save,
    Func<ChannelId, bool, Task> Subscribe,
    Func<string, IReadOnlyList<PlaylistEdit>, Task<IReadOnlyList<AddedPlaylistRow>>> Edit)
{
    public static EntityLoader Live(ICatalogRepository catalog, ILibraryEditing editing) => new(
        catalog.AlbumAsync,
        (id, cancellationToken) => catalog.ArtistAsync(new BrowseTarget(id), cancellationToken),
        (id, cancellationToken) => catalog.PlaylistAsync(new BrowseTarget(id), cancellationToken),
        (id, cancellationToken) => catalog.PodcastAsync(new BrowseTarget(id), cancellationToken),
        catalog.PodcastContinuationAsync,
        catalog.PlaylistContinuationAsync,
        catalog.BrowseContinuationAsync,
        (id, isSaved) => editing.RatePlaylistAsync(id, isSaved ? Rating.Like : Rating.Indifferent),
        (id, isSubscribed) => editing.SetSubscribedAsync(isSubscribed, id),
        (id, edits) => editing.EditPlaylistAsync(id, edits));
}
