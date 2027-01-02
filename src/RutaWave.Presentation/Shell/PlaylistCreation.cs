namespace RutaWave.Presentation.Shell;

/// <summary>How a request to create a playlist ended.</summary>
public abstract record PlaylistCreation
{
    private PlaylistCreation() { }

    public sealed record Created(string BrowseId) : PlaylistCreation;

    /// <summary>The request timed out and may have gone through; it is never resent.</summary>
    public sealed record MayExist : PlaylistCreation;
    public sealed record Failed : PlaylistCreation;

    /// <summary>The account changed while the request was in flight.</summary>
    public sealed record Discarded : PlaylistCreation;
}
