using RutaWave.Music.Catalog;
using RutaWave.Music.Library;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Library;

namespace RutaWave.Presentation.Shell;

/// <param name="Create">Returns the bare playlist id.</param>
/// <param name="Edit">One request for all edits; the result lists the rows an add created.</param>
public sealed record SidebarLoader(
    Func<CancellationToken, Task<EquatableList<Playlist>>> Playlists,
    Func<NewPlaylistDraft, Task<PlaylistId>> Create,
    Func<string, IReadOnlyList<PlaylistEdit>, Task<IReadOnlyList<AddedPlaylistRow>>> Edit,
    Func<string, Task> Delete,
    Func<string, Task> RemoveFromLibrary,
    Func<string, Task<bool>> IsOwned)
{
    public static SidebarLoader Live(ILibraryRepository library, ILibraryEditing editing, ICatalogRepository catalog) => new(
        library.SidebarPlaylistsAsync,
        draft => editing.CreatePlaylistAsync(draft.Title, draft.Description, draft.Privacy, draft.VideoIds),
        (id, edits) => editing.EditPlaylistAsync(id, edits),
        id => editing.DeletePlaylistAsync(id),
        id => editing.RatePlaylistAsync(id, Rating.Indifferent),
        async id => (await catalog.PlaylistAsync(new BrowseTarget(id))).IsOwned);
}
