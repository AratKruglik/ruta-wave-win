namespace RutaWave.Music.Catalog;

/// <summary>
/// Read access to the music catalog. The session (guest or signed in) is the implementation's concern.
/// </summary>
public interface ICatalogRepository
{
    Task<BrowsePage> HomeAsync(string? paramsValue = null, CancellationToken cancellationToken = default);
    Task<BrowsePage> BrowseAsync(BrowseTarget target, CancellationToken cancellationToken = default);
    Task<Page<Shelf>> BrowseContinuationAsync(string token, CancellationToken cancellationToken = default);
    Task<AlbumPage> AlbumAsync(BrowseTarget target, CancellationToken cancellationToken = default);

    /// <summary>Also a podcast channel (<c>UC…</c> user channel): no shuffle or radio, shelves of episode and podcast items.</summary>
    Task<ArtistPage> ArtistAsync(BrowseTarget target, CancellationToken cancellationToken = default);
    Task<PlaylistPage> PlaylistAsync(BrowseTarget target, CancellationToken cancellationToken = default);
    Task<Page<Track>> PlaylistContinuationAsync(string token, CancellationToken cancellationToken = default);

    /// <summary><c>target.BrowseId</c> is <c>MPSP…</c>. A missing show throws an exception whose remote failure is <see cref="SharedKernel.RemoteFailure.NotAvailable"/>.</summary>
    Task<PodcastPage> PodcastAsync(BrowseTarget target, CancellationToken cancellationToken = default);

    /// <summary>A stale token returns page 1 again: de-duplicate by <c>VideoId</c>.</summary>
    Task<Page<Episode>> PodcastContinuationAsync(string token, CancellationToken cancellationToken = default);
    Task<ChartsPage> ChartsAsync(string? country = null, CancellationToken cancellationToken = default);
    Task<SearchResults> SearchAsync(string query, string? paramsValue = null, CancellationToken cancellationToken = default);
    Task<Page<MusicItem>> SearchContinuationAsync(string token, CancellationToken cancellationToken = default);
    Task<SearchSuggestions> SearchSuggestionsAsync(string input, CancellationToken cancellationToken = default);
}
