using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Browse;

namespace RutaWave.Presentation.Search;

/// <param name="Sections">Empty for a filtered result, which is one list of <paramref name="Items"/>.</param>
/// <param name="IsTopResultSubscribed"><see langword="null"/> shows no Subscribe button: not an artist, or the subscription state or channel id is missing.</param>
public sealed record SearchContent(
    MusicItem? TopResult,
    EquatableList<MusicItem> Items,
    EquatableList<SearchSection> Sections,
    SearchCorrection? Correction,
    bool IsFiltered,
    BrowsePaging Paging,
    bool? IsTopResultSubscribed);
