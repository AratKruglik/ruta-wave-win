namespace RutaWave.Music.Catalog;

public abstract record MusicItem
{
    private MusicItem() { }

    public sealed record TrackItem(Track Value) : MusicItem;
    public sealed record AlbumItem(Album Value) : MusicItem;
    public sealed record ArtistItem(Artist Value) : MusicItem;
    public sealed record PlaylistItem(Playlist Value) : MusicItem;
    public sealed record LinkItem(NavigationLink Value) : MusicItem;
    public sealed record PodcastItem(Podcast Value) : MusicItem;
    public sealed record EpisodeItem(Episode Value) : MusicItem;
}
