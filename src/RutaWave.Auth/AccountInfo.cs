namespace RutaWave.Auth;

/// <summary>
/// The signed-in account as the account menu shows it.
/// </summary>
public sealed record AccountInfo(
    string Name,
    string? Handle,
    Uri? AvatarUrl);
