namespace RutaWave.Music.Catalog;

public sealed record BrowseTarget(string BrowseId, string? Params = null)
{
    public static BrowseTarget Home { get; } = new("FEmusic_home");
    public static BrowseTarget Explore { get; } = new("FEmusic_explore");
    public static BrowseTarget NewReleases { get; } = new("FEmusic_new_releases");
    public static BrowseTarget MoodsAndGenres { get; } = new("FEmusic_moods_and_genres");
    public static BrowseTarget Charts { get; } = new("FEmusic_charts");
    public static BrowseTarget LibraryLanding { get; } = new("FEmusic_library_landing");
    public static BrowseTarget LikedPlaylists { get; } = new("FEmusic_liked_playlists");
    public static BrowseTarget LikedSongs { get; } = new("FEmusic_liked_videos");
    public static BrowseTarget LikedAlbums { get; } = new("FEmusic_liked_albums");
    public static BrowseTarget LibraryArtists { get; } = new("FEmusic_library_corpus_track_artists");
    public static BrowseTarget LibrarySubscriptions { get; } = new("FEmusic_library_corpus_artists");
    public static BrowseTarget History { get; } = new("FEmusic_history");
    public static BrowseTarget LikedMusic { get; } = new("VLLM");

    /// <summary>"Episodes for Later": the account's auto-playlist of saved episodes. Never a sidebar playlist.</summary>
    public static BrowseTarget EpisodesForLater { get; } = new("VLSE");

    /// <summary>Podcasts › Channels: the channel chip's <c>params</c>, forwarded verbatim.</summary>
    public static BrowseTarget PodcastChannels { get; } = new("FEmusic_library_non_music_audio_channels_list", "ggMCCAQ%3D");
}
