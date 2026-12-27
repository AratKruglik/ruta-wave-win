using RutaWave.Music.SharedKernel;

namespace RutaWave.Music.Library;

public sealed record RateAllList(
    EquatableList<VideoId> Ids,
    /// <summary>False when some of the list could not be loaded.</summary>
    bool IsComplete = true);
