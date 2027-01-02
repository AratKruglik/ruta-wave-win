using Microsoft.UI.Xaml;
using RutaWave.Music.Catalog;
using RutaWave.Presentation.Components;

namespace RutaWave.App.Components;

/// <summary>How a list shows its tracks.</summary>
/// <param name="Number">Replaces the chart rank in the leading column (an album's track number).</param>
/// <param name="ShowsArtwork">Off for an album whose tracks have no covers, so the title does not sit behind a dead gap.</param>
/// <param name="StartsRadio">A click starts a radio from the track (Quick picks), not the track alone.</param>
/// <param name="PlaysOnDoubleClick">On the page of a list one click only puts the focus on the row; a double click or Enter plays.</param>
/// <param name="IsCurrent">Picks the playing row where the same song can be there twice.</param>
/// <param name="ShowMenu">Replaces the host's menu of the item, for a list with an action of its own.</param>
internal sealed record TrackRowOptions(
    TrackRowDensity Density,
    int? Number = null,
    bool ShowsArtwork = true,
    string? HiddenArtistId = null,
    bool StartsRadio = false,
    bool PlaysOnDoubleClick = false,
    Func<Track, bool>? IsCurrent = null,
    Action<FrameworkElement>? ShowMenu = null);
