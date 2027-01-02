using RutaWave.Music.Catalog;

namespace RutaWave.Presentation.Browse;

/// <summary>What a browse page shows.</summary>
public abstract record BrowseSource
{
    private BrowseSource() { }

    /// <param name="ChipParams">The selected mood; <see langword="null"/> without one.</param>
    public sealed record Home(string? ChipParams) : BrowseSource;
    public sealed record Target(BrowseTarget Value) : BrowseSource;

    /// <param name="Country">Without it the server picks one from the address the request comes from.</param>
    public sealed record Charts(string? Country) : BrowseSource;
}
