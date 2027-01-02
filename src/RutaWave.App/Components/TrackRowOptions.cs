using RutaWave.Presentation.Components;

namespace RutaWave.App.Components;

/// <summary>How a list shows its tracks.</summary>
/// <param name="Number">Replaces the chart rank in the leading column (an album's track number).</param>
/// <param name="ShowsArtwork">Off for an album whose tracks have no covers, so the title does not sit behind a dead gap.</param>
/// <param name="StartsRadio">A click starts a radio from the track (Quick picks), not the track alone.</param>
internal sealed record TrackRowOptions(
    TrackRowDensity Density,
    int? Number = null,
    bool ShowsArtwork = true,
    string? HiddenArtistId = null,
    bool StartsRadio = false);
