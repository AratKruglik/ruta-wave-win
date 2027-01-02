using RutaWave.Music.Catalog;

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

    public static bool IsVideoCard(this MusicItem item) =>
        item is MusicItem.TrackItem { Value.IsVideo: true } or MusicItem.EpisodeItem;

    /// <summary>Tells apart two rows of the same song in a playlist.</summary>
    public static string RowKey(this Track track) => track.PlaylistSetVideoId ?? track.VideoId.RawValue;
}
