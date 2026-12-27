namespace RutaWave.Auth;

/// <summary>
/// Port for clearing the web view profile and HTTP caches on sign-out or cancelled sign-in.
/// </summary>
public interface IWebSessionCleaner
{
    Task ClearAsync(CancellationToken cancellationToken = default);
}
