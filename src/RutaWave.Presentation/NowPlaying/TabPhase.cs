namespace RutaWave.Presentation.NowPlaying;

/// <summary>What a tab of the player page shows.</summary>
public abstract record TabPhase<T>
{
    private TabPhase() { }

    public sealed record Loading : TabPhase<T>;
    public sealed record Loaded(T Value) : TabPhase<T>;
    public sealed record Empty : TabPhase<T>;
    public sealed record Failed : TabPhase<T>;
}

/// <param name="Id">The browse id of the page.</param>
public sealed record TabEntry<T>(string Id, TabPhase<T> Phase);
