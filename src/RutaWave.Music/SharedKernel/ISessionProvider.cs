namespace RutaWave.Music.SharedKernel;

public interface ISessionProvider
{
    /// <summary>Returns the signed-in credentials, or <see langword="null"/> for a guest.</summary>
    Task<Credentials?> CurrentCredentialsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Reports that the server rejected these cookies.
    /// Returns <see langword="true"/> when the session they belong to is over or ending.
    /// </summary>
    Task<bool> ExpireSessionAsync(IReadOnlyList<SessionCookie> cookies, CancellationToken cancellationToken = default);
}
