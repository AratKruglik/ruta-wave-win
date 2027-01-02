using RutaWave.Music.SharedKernel;

namespace RutaWave.Presentation.NowPlaying;

// shortcut: only the payload the queue reads; the transfer formats, the page link and their validation come with drag and drop (row 4.11).
/// <summary>What a dragged row, selection or card carries.</summary>
/// <param name="PlaylistId">A card drag: the album or playlist, without its tracks.</param>
/// <param name="SourcePlaylistId">An own-playlist row drag: the playlist the rows came from.</param>
/// <param name="SetVideoIds">The rows' ids in <paramref name="SourcePlaylistId"/>, for reordering.</param>
public sealed record TrackDrag(
    EquatableList<string> VideoIds = default,
    string? PlaylistId = null,
    string? SourcePlaylistId = null,
    EquatableList<string> SetVideoIds = default);
