using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;

namespace RutaWave.Presentation.NowPlaying;

/// <summary>What a card, a row or the player bar shows of a <see cref="MusicItem"/>.</summary>
public static class MusicItemText
{
    public const string SubtitleSeparator = " • ";

    public static string CardTitle(this MusicItem item) => item switch
    {
        MusicItem.TrackItem { Value: var track } => track.Title,
        MusicItem.AlbumItem { Value: var album } => album.Title,
        MusicItem.ArtistItem { Value: var artist } => artist.Name,
        MusicItem.PlaylistItem { Value: var playlist } => playlist.Title,
        MusicItem.LinkItem { Value: var link } => link.Title,
        MusicItem.PodcastItem { Value: var podcast } => podcast.Title,
        MusicItem.EpisodeItem { Value: var episode } => episode.Title,
        _ => throw new InvalidOperationException($"No title for {item.GetType().Name}."),
    };

    public static string? CardSubtitle(this MusicItem item) => item switch
    {
        MusicItem.TrackItem { Value: var track } => track.Subtitle,
        MusicItem.AlbumItem { Value: var album } => album.Subtitle,
        MusicItem.ArtistItem { Value: var artist } => artist.Subtitle,
        MusicItem.PlaylistItem { Value: var playlist } => playlist.Subtitle,
        MusicItem.PodcastItem { Value: var podcast } => podcast.Subtitle,
        MusicItem.EpisodeItem { Value: var episode } => episode.Subtitle,
        _ => null,
    };

    public static Uri? ThumbnailUrl(this MusicItem item) => item switch
    {
        MusicItem.TrackItem { Value: var track } => track.ThumbnailUrl,
        MusicItem.AlbumItem { Value: var album } => album.ThumbnailUrl,
        MusicItem.ArtistItem { Value: var artist } => artist.ThumbnailUrl,
        MusicItem.PlaylistItem { Value: var playlist } => playlist.ThumbnailUrl,
        MusicItem.PodcastItem { Value: var podcast } => podcast.ThumbnailUrl,
        MusicItem.EpisodeItem { Value: var episode } => episode.ThumbnailUrl,
        _ => null,
    };

    /// <summary>
    /// The subtitle split into its parts, with the ones that name the item's artist, album or show made links.
    /// <see langword="null"/> when no part can link, so the caller keeps the plain, wrapping text.
    /// </summary>
    public static EquatableList<ItemRef>? SubtitleRefs(this MusicItem item)
    {
        if (item.CardSubtitle() is not { } subtitle)
        {
            return null;
        }

        ItemRef[] known = [.. LinkableRefs(item).Where(link => link.BrowseId is not null)];
        ItemRef[] parts = [.. subtitle.Split(SubtitleSeparator)
            .Select(part => known.FirstOrDefault(link => link.Name == part) ?? new ItemRef(part, null))];
        return parts.Any(part => part.BrowseId is not null) ? new EquatableList<ItemRef>(parts) : null;
    }

    public static bool IsExplicit(this MusicItem item) =>
        item is MusicItem.TrackItem { Value.IsExplicit: true } or MusicItem.AlbumItem { Value.IsExplicit: true };

    public static bool CanPlay(this MusicItem item) => item is not (MusicItem.ArtistItem or MusicItem.LinkItem);

    public static bool IsVideoCard(this MusicItem item) =>
        item is MusicItem.TrackItem { Value.IsVideo: true } or MusicItem.EpisodeItem;

    private static IEnumerable<ItemRef> LinkableRefs(MusicItem item) => item switch
    {
        MusicItem.TrackItem { Value: var track } => track.Album is { } album ? track.Artists.Append(album) : track.Artists,
        MusicItem.AlbumItem { Value: var album } => album.Artists,
        MusicItem.EpisodeItem { Value.Podcast: { } podcast } => [podcast],
        _ => [],
    };

    /// <summary>Tells apart two rows of the same song in a playlist.</summary>
    public static string RowKey(this Track track) => track.PlaylistSetVideoId ?? track.VideoId.RawValue;
}
