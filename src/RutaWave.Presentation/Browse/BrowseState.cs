namespace RutaWave.Presentation.Browse;

public abstract record BrowseState
{
    private BrowseState() { }

    public sealed record Loading : BrowseState;
    public sealed record Loaded(BrowseContent Content) : BrowseState;
    public sealed record Empty : BrowseState;
    public sealed record Failed : BrowseState;
}
