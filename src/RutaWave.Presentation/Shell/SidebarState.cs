using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;

namespace RutaWave.Presentation.Shell;

/// <summary>The playlists of the sidebar.</summary>
public abstract record SidebarState
{
    private SidebarState() { }

    public sealed record Loading : SidebarState;

    /// <param name="Playlists">Liked music first; empty for a guest.</param>
    public sealed record Loaded(EquatableList<Playlist> Playlists) : SidebarState;
    public sealed record Failed : SidebarState;
}
