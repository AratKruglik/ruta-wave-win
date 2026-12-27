using RutaWave.Music.SharedKernel;

namespace RutaWave.Music.Catalog;

public sealed record BrowsePage(
    string? Title,
    EquatableList<Chip> Chips,
    Page<Shelf> Shelves,
    DescriptionShelf? About = null);
