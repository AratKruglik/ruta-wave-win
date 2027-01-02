namespace RutaWave.Presentation.Search;

public abstract record SearchState
{
    private SearchState() { }

    public sealed record Loading : SearchState;
    public sealed record Loaded(SearchContent Content) : SearchState;
    public sealed record Empty : SearchState;
    public sealed record Failed : SearchState;
}
