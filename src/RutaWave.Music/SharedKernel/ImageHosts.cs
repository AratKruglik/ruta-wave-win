namespace RutaWave.Music.SharedKernel;

/// <summary>The hosts covers and avatars come from; an address on any other host is never loaded.</summary>
public static class ImageHosts
{
    private static readonly string[] Allowed = ["ggpht.com", "googleusercontent.com", "ytimg.com", "gstatic.com"];

    public static bool IsAllowed(Uri url)
    {
        ArgumentNullException.ThrowIfNull(url);
        return url.IsAbsoluteUri
            && url.Scheme == Uri.UriSchemeHttps
            && Allowed.Any(host => url.Host.Equals(host, StringComparison.OrdinalIgnoreCase)
                || url.Host.EndsWith("." + host, StringComparison.OrdinalIgnoreCase));
    }
}
