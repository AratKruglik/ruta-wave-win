namespace RutaWave.InnerTube;

/// <summary>
/// Categories of failures produced by <see cref="InnerTubeClient"/> and request builders
/// (maps to macOS <c>InnerTubeError</c>).
/// </summary>
public enum InnerTubeErrorKind
{
    MissingSapisid,
    Unauthorized,
    /// <summary>A 401 that ended the session it was sent with.</summary>
    SessionEnded,
    Network,
    HttpStatus,
    UnexpectedResponse,
    /// <summary>A private, deleted or non-existent playlist, album or artist: the server answers 200 without <c>contents</c>.</summary>
    NotAvailable,
    /// <summary>A mutation was called as a guest. No request was sent.</summary>
    SignInRequired,
    /// <summary>A mutation argument failed client-side validation. No request was sent.</summary>
    InvalidArgument,
    /// <summary>The session now acts as another channel or profile than the caller's data belongs to. No request was sent.</summary>
    IdentityChanged,
}
