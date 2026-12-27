using RutaWave.Music.SharedKernel;

namespace RutaWave.Auth;

/// <summary>
/// The identities the account switcher lists.
/// </summary>
/// <param name="Identities">Available identities for the account.</param>
/// <param name="IsComplete">
/// <see langword="false"/> when an item was dropped as ambiguous: a channel missing from such a list may still exist.
/// </param>
public sealed record AccountSwitcher(
    EquatableList<AccountIdentity> Identities,
    bool IsComplete);
