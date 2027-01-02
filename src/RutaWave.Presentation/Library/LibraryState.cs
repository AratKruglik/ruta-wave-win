namespace RutaWave.Presentation.Library;

public abstract record LibraryState
{
    private LibraryState() { }

    public sealed record Loading : LibraryState;
    public sealed record Loaded(LibraryContent Content) : LibraryState;
    public sealed record Failed : LibraryState;
}
