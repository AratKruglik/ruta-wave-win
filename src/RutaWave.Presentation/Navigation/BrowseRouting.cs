using RutaWave.Music.Catalog;

namespace RutaWave.Presentation.Navigation;

public static class BrowseRouting
{
    public const string MoodCategoryId = "FEmusic_moods_and_genres_category";

    public static BrowseTarget LibraryPodcasts { get; } = new("FEmusic_library_non_music_audio_list");

    public static Route ToRoute(this BrowseTarget target)
    {
        string id = target.BrowseId;
        if (id == MoodCategoryId && target.Params is { } mood)
        {
            return new Route.Explore(new ExploreRoute.Mood(mood));
        }

        return id switch
        {
            _ when id == BrowseTarget.NewReleases.BrowseId => new Route.Explore(new ExploreRoute.NewReleases()),
            _ when id == BrowseTarget.Charts.BrowseId => new Route.Explore(new ExploreRoute.Charts()),
            _ when id == BrowseTarget.MoodsAndGenres.BrowseId => new Route.Explore(new ExploreRoute.Moods()),
            _ when id.StartsWith("VL", StringComparison.Ordinal) => new Route.Playlist(id),
            _ when id.StartsWith("MPSP", StringComparison.Ordinal) => new Route.Podcast(id),
            _ when id.StartsWith("MPREb", StringComparison.Ordinal) => new Route.Album(id, target.Params),
            // "Live performances" and "Playlists by …" Show all carry params and are browse pages, not the artist page.
            _ when id.StartsWith("UC", StringComparison.Ordinal) && target.Params is null => new Route.Artist(id),
            _ => new Route.More(id, target.Params),
        };
    }

    /// <summary><see langword="null"/> when a click plays the item: songs, videos, episodes and radio cards (<c>RD…</c>, which have no page).</summary>
    public static Route? ToRoute(this MusicItem item) => item switch
    {
        MusicItem.AlbumItem { Value: var album } => new Route.Album(album.BrowseId, album.Params),
        MusicItem.ArtistItem { Value: var artist } => new Route.Artist(artist.BrowseId),
        MusicItem.PlaylistItem { Value: var playlist } when playlist.BrowseId.StartsWith("VL", StringComparison.Ordinal) =>
            new Route.Playlist(playlist.BrowseId),
        MusicItem.LinkItem { Value: var link } => link.Target.ToRoute(),
        MusicItem.PodcastItem { Value: var podcast } => new Route.Podcast(podcast.BrowseId),
        _ => null,
    };
}
