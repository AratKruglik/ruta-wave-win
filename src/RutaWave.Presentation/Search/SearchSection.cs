using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;

namespace RutaWave.Presentation.Search;

/// <param name="ShowAllParams">The filter "Show all" opens; <see langword="null"/> when the server offers none.</param>
public sealed record SearchSection(SearchSectionKind Kind, EquatableList<MusicItem> Items, string? ShowAllParams);
