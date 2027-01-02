using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;

namespace RutaWave.Presentation.Browse;

public sealed record BrowseContent(
    string? Title,
    EquatableList<Chip> Chips,
    EquatableList<Shelf> Shelves,
    EquatableList<ChartCountry> Countries,
    string? SelectedCountry,
    BrowsePaging Paging);
