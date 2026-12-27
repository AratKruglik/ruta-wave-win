namespace RutaWave.Music.SharedKernel;

/// <summary>
/// Platform-neutral representation of an HTTP cookie kept in a user session.
/// </summary>
public sealed record SessionCookie(
    string Name,
    string Value,
    string Domain,
    string Path = "/",
    DateTimeOffset? Expires = null,
    bool IsSecure = false,
    bool IsHttpOnly = false);
