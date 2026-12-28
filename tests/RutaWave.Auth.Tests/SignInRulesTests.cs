using RutaWave.Music.SharedKernel;
using Xunit;

namespace RutaWave.Auth.Tests;

public class SignInRulesTests
{
    private static readonly Uri Music = new("https://music.youtube.com/");

    [Fact]
    public void CompleteWhenMusicHostAndSapisidOnYoutube()
    {
        Assert.True(SignInRules.IsSignInComplete(Music, [AuthTestHelpers.MakeCookie("SAPISID")]));
    }

    [Fact]
    public void IncompleteCases()
    {
        SessionCookie sapisid = AuthTestHelpers.MakeCookie("SAPISID");
        Assert.False(SignInRules.IsSignInComplete(Music, [AuthTestHelpers.MakeCookie("SAPISID", domain: ".google.com")]));
        Assert.False(SignInRules.IsSignInComplete(new Uri("https://www.youtube.com/"), [sapisid]));
        Assert.False(SignInRules.IsSignInComplete(new Uri("https://accounts.google.com/"), [sapisid]));
        Assert.False(SignInRules.IsSignInComplete(Music, []));
        Assert.False(SignInRules.IsSignInComplete(null, [sapisid]));
    }

    [Fact]
    public void PartialSetIsCompleteButNotRestorable()
    {
        List<SessionCookie> partial = [AuthTestHelpers.MakeCookie("SAPISID")];
        Assert.True(SignInRules.IsSignInComplete(Music, partial));
        SessionCookies.RestoreOutcome outcome = SessionCookies.Restore(SessionCookies.Encode(partial), DateTimeOffset.UtcNow);
        Assert.IsType<SessionCookies.RestoreOutcome.SignedOut>(outcome);
    }

    [Theory]
    [InlineData("https://accounts.google.com/x", true)]
    [InlineData("https://accounts.youtube.com/", true)]
    [InlineData("https://consent.google.com/", true)]
    [InlineData("https://consent.youtube.com/", true)]
    [InlineData("https://music.youtube.com/", true)]
    [InlineData("https://www.youtube.com/", true)]
    [InlineData("https://myaccount.google.com/", true)]
    [InlineData("https://www.google.com/", true)]
    [InlineData("https://Accounts.Google.com/", true)]
    [InlineData("https://gds.google.com/web/landing", true)]
    [InlineData("https://accounts.google.com.ua/accounts/SetSID", true)]
    [InlineData("https://accounts.google.de/accounts/SetSID", true)]
    [InlineData("https://accounts.google.co.uk/accounts/SetSID", true)]
    [InlineData("https://accounts.google.cat/accounts/SetSID", true)]
    [InlineData("https://accounts.google.de/accounts/SetSID?continue=x", true)]
    [InlineData("https://accounts.google.de/ServiceLogin", false)]
    [InlineData("https://accounts.google.com.ua/", false)]
    [InlineData("https://accounts.google.de/accounts/SetSID/", false)]
    [InlineData("https://accounts.google.de/accounts/setsid", false)]
    [InlineData("https://accounts.google.de//accounts/SetSID", false)]
    [InlineData("https://accounts.google.de/accounts/SetSID/x", false)]
    [InlineData("https://accounts.google.de:8443/accounts/SetSID", true)]
    [InlineData("https://accounts.google.xyz/accounts/SetSID", false)]
    [InlineData("https://accounts.google.com.evil.ua/accounts/SetSID", false)]
    [InlineData("https://evil.accounts.google.com.ua/accounts/SetSID", false)]
    [InlineData("https://accounts.google.com.ua.evil.com/accounts/SetSID", false)]
    [InlineData("http://accounts.google.de/accounts/SetSID", false)]
    [InlineData("https://accounts.google.xyz/", false)]
    [InlineData("https://accounts.google.com.evil.ua/", false)]
    [InlineData("https://evil.accounts.google.com.ua/", false)]
    [InlineData("https://accounts.google.com.ua.evil.com/", false)]
    [InlineData("http://accounts.google.com.ua/", false)]
    [InlineData("http://accounts.google.com/", false)]
    [InlineData("https://google.com.evil.example/", false)]
    [InlineData("https://notyoutube.com/", false)]
    [InlineData("https://evil.example/", false)]
    [InlineData("about:blank", false)]
    public void Allowlist(string url, bool allowed)
    {
        Assert.Equal(allowed, SignInRules.IsAllowedMainFrameNavigation(new Uri(url)));
    }

    private static readonly string[] KeptDomains = ["youtube.com", ".youtube.com", "music.youtube.com"];
    private static readonly string[] DroppedDomains = [".google.com", "www.youtube.com", "notyoutube.com"];

    [Fact]
    public void MusicCookiesFiltersByDomain()
    {
        List<SessionCookie> kept = KeptDomains
            .Select(d => AuthTestHelpers.MakeCookie("a", domain: d))
            .ToList();
        List<SessionCookie> dropped = DroppedDomains
            .Select(d => AuthTestHelpers.MakeCookie("a", domain: d))
            .ToList();

        Assert.Equal(
            kept.Select(c => c.Domain),
            SignInRules.MusicCookies([.. kept, .. dropped]).Select(c => c.Domain));
    }

    [Fact]
    public void SignInUrlStartsOnAllowedHostOverHttps()
    {
        Assert.True(SignInRules.IsAllowedMainFrameNavigation(SignInRules.SignInUri));
    }

    [Fact]
    public void UserAgentFormatsWebView2Version()
    {
        string ua = SignInRules.FormatUserAgent("135.0.3179.54");
        Assert.EndsWith("Chrome/135.0.0.0 Safari/537.36 Edg/135.0.0.0", ua, StringComparison.Ordinal);
        Assert.Equal(ua, SignInRules.FormatUserAgent("135.0.0.0"));
        Assert.Equal(SignInRules.FormatUserAgent(SignInRules.DefaultWebView2Version), SignInRules.FormatUserAgent("beta.1"));
        Assert.Equal(SignInRules.FormatUserAgent(SignInRules.DefaultWebView2Version), SignInRules.FormatUserAgent(" "));
        Assert.Contains("Chrome/", SignInRules.UserAgent);
        Assert.Contains("Edg/", SignInRules.UserAgent);
    }
}
