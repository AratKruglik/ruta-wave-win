using RutaWave.Music.Catalog;

namespace RutaWave.Presentation.Search;

/// <summary>A row of the list under the search field.</summary>
public abstract record SearchFieldRow
{
    private SearchFieldRow() { }

    public sealed record History(SearchHistoryEntry Entry) : SearchFieldRow;
    public sealed record Query(string Text) : SearchFieldRow;
    public sealed record Item(MusicItem Value) : SearchFieldRow;
}
