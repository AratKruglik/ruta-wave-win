using RutaWave.Music.Catalog;

namespace RutaWave.Presentation.Entity;

/// <summary>Which page to load.</summary>
public abstract record EntityKind
{
    private EntityKind() { }

    public sealed record Album(BrowseTarget Target) : EntityKind;
    public sealed record Artist(string BrowseId) : EntityKind;
    public sealed record Playlist(string BrowseId) : EntityKind;
    public sealed record Podcast(string BrowseId) : EntityKind;
}
