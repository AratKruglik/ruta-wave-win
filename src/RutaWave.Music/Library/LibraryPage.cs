using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;

namespace RutaWave.Music.Library;

public sealed record LibraryPage(
    EquatableList<Chip> Sections,
    EquatableList<LibrarySort> SortOptions,
    Page<MusicItem> Items);
