namespace RutaWave.Presentation.Entity;

/// <summary>A successful save or unsave, for the sidebar and the Library.</summary>
public abstract record LibraryChange
{
    private LibraryChange() { }

    public sealed record Playlist(Music.Catalog.Playlist Value, bool IsSaved) : LibraryChange;
    public sealed record Album(string BrowseId, bool IsSaved) : LibraryChange;
    public sealed record Podcast : LibraryChange;
}
