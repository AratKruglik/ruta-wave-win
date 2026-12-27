using RutaWave.Music.SharedKernel;

namespace RutaWave.Music.Catalog;

public sealed record ChartsPage(
    BrowsePage Page,
    EquatableList<ChartCountry> Countries,
    string? SelectedCountry);
