namespace RutaWave.Presentation.Entity;

/// <summary>A successful save, unsave or rename, for the sidebar and the Library.</summary>
public abstract record LibraryChange
{
    private LibraryChange() { }

    public sealed record Playlist(Music.Catalog.Playlist Value, bool IsSaved) : LibraryChange;
    public sealed record Album(string BrowseId, bool IsSaved) : LibraryChange;
    public sealed record Podcast : LibraryChange;

    /// <summary>The title, description or privacy of the user's own playlist; the macOS app shows it only after a reload.</summary>
    public sealed record PlaylistDetails : LibraryChange;
}
