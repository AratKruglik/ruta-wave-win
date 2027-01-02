using RutaWave.Music.Catalog;

namespace RutaWave.Presentation.Entity;

/// <summary>What the server answered for the page.</summary>
public abstract record EntityPage
{
    private EntityPage() { }

    public sealed record Album(AlbumPage Value) : EntityPage;
    public sealed record Artist(ArtistPage Value) : EntityPage;
    public sealed record Playlist(PlaylistPage Value) : EntityPage;
    public sealed record Podcast(PodcastPage Value) : EntityPage;
}
