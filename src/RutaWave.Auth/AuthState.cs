using RutaWave.Music.SharedKernel;

namespace RutaWave.Auth;

/// <summary>
/// The authentication state of <see cref="AuthSession"/>.
/// </summary>
public abstract record AuthState
{
    private AuthState()
    {
    }

    public bool IsSignedIn => this is SignedIn;

    public sealed record SignedOut : AuthState;

    public sealed record SignedIn(EquatableList<SessionCookie> Cookies) : AuthState;

    public sealed record StoreUnavailable(SessionStoreException Error) : AuthState;
}
