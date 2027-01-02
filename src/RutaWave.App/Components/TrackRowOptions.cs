using RutaWave.Music.Catalog;
using RutaWave.Presentation.Components;

namespace RutaWave.App.Components;

/// <summary>How a list shows its tracks.</summary>
/// <param name="Number">Replaces the chart rank in the leading column (an album's track number).</param>
/// <param name="ShowsArtwork">Off for an album whose tracks have no covers, so the title does not sit behind a dead gap.</param>
/// <param name="StartsRadio">Playing starts a radio from the track (Quick picks), not the track alone.</param>
/// <param name="IsCurrent">Picks the playing row where the same song can be there twice.</param>
/// <param name="List">The selection the row belongs to. Without one a click plays.</param>
/// <param name="Key">The row in <paramref name="List"/>.</param>
/// <param name="Place">What the menu of the row offers.</param>
/// <param name="OnAction">Carries out what only the list can do, such as a removal.</param>
/// <param name="SourcePlaylistId">The browse id of the user's own playlist the row is in.</param>
/// <param name="OnPlay">Jumps to the row of the queue instead of starting the track anew; off while the queue is locked.</param>
internal sealed record TrackRowOptions(
    TrackRowDensity Density,
    int? Number = null,
    bool ShowsArtwork = true,
    string? HiddenArtistId = null,
    bool StartsRadio = false,
    Func<Track, bool>? IsCurrent = null,
    TrackListSelection? List = null,
    string Key = "",
    ItemPlace? Place = null,
    Action<ItemAction>? OnAction = null,
    string? SourcePlaylistId = null,
    Action? OnPlay = null);

/// <summary>A track in a list with a selection.</summary>
/// <param name="Key">Tells the row apart from another one with the same song.</param>
internal sealed record TrackEntry(string Key, Track Song, int? Number = null)
{
    /// <summary>The rows of the songs a selection has, in the same order.</summary>
    public static List<object> Of(TrackListSelection list) => [.. list.Songs.Select((song, i) => new TrackEntry(list.Keys[i], song))];
}
