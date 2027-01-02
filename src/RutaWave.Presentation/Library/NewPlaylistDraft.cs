using RutaWave.Music.Catalog;
using RutaWave.Music.Library;
using RutaWave.Music.SharedKernel;

namespace RutaWave.Presentation.Library;

/// <summary>The fields of the New playlist and Edit playlist dialogs.</summary>
public sealed record NewPlaylistDraft(
    string Title = "",
    string Description = "",
    PlaylistPrivacy Privacy = PlaylistPrivacy.Private,
    EquatableList<VideoId> VideoIds = default)
{
    public bool IsValid => PlaylistEdit.ValidTitle(Title) is not null;

    public static NewPlaylistDraft Of(PlaylistPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return new NewPlaylistDraft(page.Header.Title, page.Header.Description ?? "", page.Privacy ?? PlaylistPrivacy.Private);
    }

    /// <summary>The edits that turn <paramref name="original"/> into this draft; only changed fields.</summary>
    public IReadOnlyList<PlaylistEdit> EditsFrom(NewPlaylistDraft original)
    {
        ArgumentNullException.ThrowIfNull(original);
        List<PlaylistEdit> edits = [];
        if (PlaylistEdit.ValidTitle(Title) is { } valid && valid != original.Title)
        {
            edits.Add(new PlaylistEdit.Rename(valid));
        }

        if (Description != original.Description)
        {
            edits.Add(new PlaylistEdit.SetDescription(Description));
        }

        if (Privacy != original.Privacy)
        {
            edits.Add(new PlaylistEdit.SetPrivacy(Privacy));
        }

        return edits;
    }
}
