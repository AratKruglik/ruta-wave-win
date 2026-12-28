namespace RutaWave.Music.SharedKernel;

/// <summary>
/// Platform-neutral representation of an HTTP cookie kept in a user session.
/// </summary>
public sealed record SessionCookie(
    string Name,
    string Value,
    string Domain,
    string Path = "/",
    DateTimeOffset? Expires = null,
    bool IsSecure = false,
    bool IsHttpOnly = false)
{
    // Value is the session secret: it must not reach logs through ToString.
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append(System.Globalization.CultureInfo.InvariantCulture,
            $"Name = {Name}, Value = ***, Domain = {Domain}, Path = {Path}, Expires = {Expires}, IsSecure = {IsSecure}, IsHttpOnly = {IsHttpOnly}");
        return true;
    }
}
