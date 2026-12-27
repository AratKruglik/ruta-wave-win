namespace RutaWave.Music.SharedKernel;

/// <summary>
/// Signed-in identity for a request.
/// </summary>
/// <param name="Cookies">Session cookies.</param>
/// <param name="PageId">The brand account (YouTube channel) to act as; <see langword="null"/> is the personal profile.</param>
public sealed record Credentials(
    EquatableList<SessionCookie> Cookies,
    string? PageId = null);
