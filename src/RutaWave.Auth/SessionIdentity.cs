namespace RutaWave.Auth;

/// <summary>
/// Who the app acts as. Data, the player and cached pages belong to one identity.
/// </summary>
public abstract record SessionIdentity
{
    private SessionIdentity()
    {
    }

    public bool IsSignedIn => this is not Guest;

    public sealed record Guest : SessionIdentity;

    public sealed record Personal : SessionIdentity;

    public sealed record Channel(string PageId) : SessionIdentity;
}
