using RutaWave.Music.SharedKernel;

namespace RutaWave.Auth;

/// <summary>
/// Pure rules governing the Google sign-in flow: entry URL, allowed hosts, cookie filtering, and completion check.
/// </summary>
public static class SignInRules
{
    public const string DefaultWebView2Version = "131.0.0.0";

    public static readonly Uri SignInUri = new(
        "https://accounts.google.com/ServiceLogin?ltmpl=music&service=youtube&continue=https%3A%2F%2Fmusic.youtube.com%2F");

    public static readonly IReadOnlySet<string> AllowedHosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "accounts.google.com",
        "accounts.youtube.com",
        "consent.google.com",
        "consent.youtube.com",
        "music.youtube.com",
        "www.youtube.com",
        "myaccount.google.com",
        "www.google.com",
        "gds.google.com",
    };

    /// <summary>
    /// User-Agent string sent by the InnerTube HTTP client and matching the WebView2 Runtime.
    /// Set once at app start-up from the installed WebView2 Runtime version (row 1.3).
    /// </summary>
    public static string UserAgent { get; set; } = FormatUserAgent(DefaultWebView2Version);

    public static string FormatUserAgent(string webView2Version)
    {
        string major = (webView2Version ?? string.Empty).Trim().Split('.')[0];
        string version = major.Length > 0 && major.All(char.IsAsciiDigit) ? $"{major}.0.0.0" : DefaultWebView2Version;
        return $"Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/{version} Safari/537.36 Edg/{version}";
    }

    public static bool IsAllowedMainFrameNavigation(Uri uri)
    {
        if (!uri.IsAbsoluteUri || !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string host = uri.Host.ToLowerInvariant();
        return AllowedHosts.Contains(host) || IsRegionalSetSid(uri, host);
    }

    // Google redirects SetSID to a country-specific accounts domain (e.g. accounts.google.com.ua).
    private static bool IsRegionalSetSid(Uri uri, string host)
    {
        const string prefix = "accounts.";
        return host.StartsWith(prefix, StringComparison.Ordinal)
            && GoogleSupportedDomains.All.Contains(host[prefix.Length..])
            && string.Equals(uri.AbsolutePath, "/accounts/SetSID", StringComparison.Ordinal);
    }

    public static IReadOnlyList<SessionCookie> MusicCookies(IReadOnlyList<SessionCookie> cookies) =>
        cookies.Where(c =>
        {
            string domain = NormalizedDomain(c);
            return domain is "youtube.com" or "music.youtube.com";
        }).ToList();

    public static bool IsSignInComplete(Uri? mainFrameUri, IReadOnlyList<SessionCookie> cookies)
    {
        if (mainFrameUri is null || !mainFrameUri.IsAbsoluteUri ||
            !string.Equals(mainFrameUri.Host, "music.youtube.com", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return MusicCookies(cookies).Any(c => c.Name == "SAPISID");
    }

    private static string NormalizedDomain(SessionCookie cookie)
    {
        string domain = cookie.Domain.ToLowerInvariant();
        return domain.StartsWith('.') ? domain[1..] : domain;
    }
}
