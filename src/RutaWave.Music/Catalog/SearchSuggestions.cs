using RutaWave.Music.SharedKernel;

namespace RutaWave.Music.Catalog;

public sealed record SearchSuggestions(
    EquatableList<string> Queries = default,
    EquatableList<MusicItem> Items = default,
    EquatableList<SearchHistoryEntry> History = default);
