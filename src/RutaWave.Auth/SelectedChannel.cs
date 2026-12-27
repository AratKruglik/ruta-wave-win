namespace RutaWave.Auth;

/// <summary>
/// The brand account (YouTube channel) the user acts as instead of the personal profile.
/// </summary>
/// <param name="PageId">ASCII-digit brand account identifier.</param>
/// <param name="Name">Kept so the app can name the channel after it disappears from the account.</param>
public sealed record SelectedChannel(
    string PageId,
    string Name)
{
    /// <summary>
    /// A brand account id is ASCII digits; anything else never reaches a header or a URL.
    /// </summary>
    public static bool IsValid(string pageId) =>
        !string.IsNullOrEmpty(pageId) && pageId.All(char.IsAsciiDigit);
}
