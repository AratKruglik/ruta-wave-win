namespace RutaWave.Music.SharedKernel;

/// <summary>
/// What a caller outside the adapter needs to know about a failed request.
/// </summary>
public enum RemoteFailure
{
    /// <summary>The item is private, deleted or never existed.</summary>
    NotAvailable,
    /// <summary>The session was rejected.</summary>
    Unauthorized,
    /// <summary>The session was rejected and is over or ending: the sign-in sheet explains it.</summary>
    SessionEnded,
    RateLimited,
    /// <summary>The server answered with something the adapter could not read.</summary>
    UnreadableResponse,
    /// <summary>No answer, or a server error: worth retrying a read later.</summary>
    Transient,
    Failed,
    /// <summary>Nothing was sent: the session acts as another channel now.</summary>
    IdentityChanged
}
