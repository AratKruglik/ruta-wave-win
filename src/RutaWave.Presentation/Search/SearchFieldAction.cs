using RutaWave.Music.Catalog;
using RutaWave.Presentation.Navigation;

namespace RutaWave.Presentation.Search;

/// <summary>What the search field asks the window to do.</summary>
public abstract record SearchFieldAction
{
    private SearchFieldAction() { }

    public sealed record Search(string Query) : SearchFieldAction;
    public sealed record Open(Route Route) : SearchFieldAction;
    public sealed record Radio(Track Track) : SearchFieldAction;
    public sealed record Play(MusicItem Item) : SearchFieldAction;
}
