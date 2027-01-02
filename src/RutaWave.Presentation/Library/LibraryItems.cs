using System.Globalization;
using RutaWave.Music.Catalog;

namespace RutaWave.Presentation.Library;

internal static class LibraryItems
{
    public static string Key(MusicItem item) => item switch
    {
        MusicItem.TrackItem { Value: var song } => song.VideoId.RawValue,
        MusicItem.AlbumItem { Value: var album } => album.BrowseId,
        MusicItem.PlaylistItem { Value: var playlist } => playlist.BrowseId,
        MusicItem.ArtistItem { Value: var artist } => artist.BrowseId,
        MusicItem.LinkItem { Value: var link } => link.Title,
        MusicItem.PodcastItem { Value: var podcast } => podcast.BrowseId,
        MusicItem.EpisodeItem { Value: var episode } => episode.VideoId.RawValue,
        _ => throw new ArgumentOutOfRangeException(nameof(item)),
    };

    /// <summary>By title as File Explorer does: the case does not matter and numbers count as numbers.</summary>
    public static int CompareTitles(MusicItem left, MusicItem right) => CultureInfo.CurrentCulture.CompareInfo.Compare(
        Title(left), Title(right), CompareOptions.IgnoreCase | CompareOptions.NumericOrdering);

    private static string Title(MusicItem item) => item switch
    {
        MusicItem.TrackItem { Value: var song } => song.Title,
        MusicItem.AlbumItem { Value: var album } => album.Title,
        MusicItem.PlaylistItem { Value: var playlist } => playlist.Title,
        MusicItem.ArtistItem { Value: var artist } => artist.Name,
        MusicItem.LinkItem { Value: var link } => link.Title,
        MusicItem.PodcastItem { Value: var podcast } => podcast.Title,
        MusicItem.EpisodeItem { Value: var episode } => episode.Title,
        _ => throw new ArgumentOutOfRangeException(nameof(item)),
    };
}
