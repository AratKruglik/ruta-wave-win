using RutaWave.Music.SharedKernel;

namespace RutaWave.Music.Catalog;

/// <summary>
/// Unfiltered: a flat server-ordered list without a continuation. Filtered: one type, paged.
/// </summary>
public sealed record SearchResults(
    EquatableList<Chip> Chips,
    MusicItem? TopResult,
    Page<MusicItem> Items,
    SearchCorrection? Correction);
