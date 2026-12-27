namespace RutaWave.Auth;

/// <summary>
/// One identity of the signed-in Google account: its personal profile (<see cref="PageId"/> is <see langword="null"/>) or a brand channel.
/// </summary>
public sealed record AccountIdentity(
    string Name,
    Uri? AvatarUrl,
    string? PageId)
{
    public string Id => PageId ?? "personal";
}
