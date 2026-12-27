using RutaWave.Music.SharedKernel;

namespace RutaWave.Music.Catalog;

public sealed record Shelf(
    string? Title,
    ShelfLayout Layout,
    EquatableList<MusicItem> Items,
    string? Strapline = null,
    BrowseTarget? More = null);
