using RutaWave.Music.SharedKernel;

namespace RutaWave.Music.Catalog;

/// <summary>
/// A podcast show card or row. <paramref name="BrowseId"/> is <c>MPSP…</c>.
/// </summary>
public sealed record Podcast(
    string BrowseId,
    string Title,
    string? Subtitle = null,
    Uri? ThumbnailUrl = null,
    WatchTarget? PlayTarget = null)
{
    /// <summary>The bare <c>PL…</c> id behind the page, the target of save and remove.</summary>
    public PlaylistId? PlaylistId =>
        BrowseId.StartsWith("MPSP", StringComparison.Ordinal) &&
        SharedKernel.PlaylistId.TryCreate(BrowseId[4..], out PlaylistId id)
            ? id
            : null;
}
