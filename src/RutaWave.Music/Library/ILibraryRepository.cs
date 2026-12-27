using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;

namespace RutaWave.Music.Library;

/// <summary>
/// Read access to the signed-in user's library. A guest gets nothing from it.
/// </summary>
public interface ILibraryRepository
{
    Task<LibraryPage> LibraryAsync(BrowseTarget target, CancellationToken cancellationToken = default);

    /// <summary>The section in another server order, by <see cref="LibrarySort.Continuation"/>.</summary>
    Task<LibraryPage> LibraryReloadAsync(string token, CancellationToken cancellationToken = default);

    Task<Page<MusicItem>> LibraryContinuationAsync(string token, CancellationToken cancellationToken = default);

    Task<EquatableList<HistoryDay>> HistoryAsync(CancellationToken cancellationToken = default);

    /// <summary>Never contains <see cref="BrowseTarget.EpisodesForLater"/>.</summary>
    Task<EquatableList<Playlist>> SidebarPlaylistsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// "Episodes for Later" (<see cref="BrowseTarget.EpisodesForLater"/>), in server order. Episode rows only: any other row is dropped.
    /// Signed-in only: the caller gates on the session (a guest result is undefined).
    /// </summary>
    Task<Page<Episode>> EpisodesForLaterAsync(CancellationToken cancellationToken = default);

    Task<Page<Episode>> EpisodesForLaterContinuationAsync(string token, CancellationToken cancellationToken = default);

    /// <summary>
    /// The channels the account subscribes to (Podcasts › Channels), in server order. Each opens with <see cref="ICatalogRepository.ArtistAsync"/>.
    /// Signed-in only: the caller gates on the session.
    /// </summary>
    Task<Page<Artist>> PodcastChannelsAsync(CancellationToken cancellationToken = default);

    /// <summary>A stale token returns page 1 again: de-duplicate by <c>BrowseId</c>.</summary>
    Task<Page<Artist>> PodcastChannelsContinuationAsync(string token, CancellationToken cancellationToken = default);
}
