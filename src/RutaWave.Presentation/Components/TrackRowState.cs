namespace RutaWave.Presentation.Components;

/// <summary>What a track row shows besides the track.</summary>
/// <param name="Number">Replaces the chart rank in the leading column (an album's track number).</param>
public readonly record struct TrackRowState(
    int? Number = null,
    bool IsLiked = false,
    bool IsCurrent = false,
    bool IsPaused = false);
