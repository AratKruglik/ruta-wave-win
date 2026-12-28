using RutaWave.Music.Playback;
using RutaWave.Music.SharedKernel;
using Xunit;

namespace RutaWave.PlayerEngine.Tests;

public class PlayerRulesTests
{
    [Fact]
    public void AllowsPlayerHost()
    {
        Assert.True(PlayerRules.IsAllowedMainFrameNavigation(new Uri("https://music.youtube.com/watch?v=x")));
        Assert.True(PlayerRules.IsAllowedMainFrameNavigation(new Uri("https://music.youtube.com:443/")));
    }

    [Theory]
    [InlineData("http://music.youtube.com")]
    [InlineData("https://evil.example")]
    [InlineData("https://music.youtube.com.evil.example")]
    [InlineData("https://music.youtube.com@evil.example")]
    [InlineData("https://user@music.youtube.com")]
    [InlineData("https://music.youtube.com:8443")]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:text/html,x")]
    [InlineData("file:///etc/passwd")]
    [InlineData("https://www.youtube.com/watch?v=x")]
    [InlineData("https://accounts.google.com/")]
    public void Rejects(string url)
    {
        Uri.TryCreate(url, UriKind.Absolute, out Uri? uri);
        Assert.False(PlayerRules.IsAllowedMainFrameNavigation(uri));
    }

    [Theory]
    [InlineData(30.0, 200.0, null, true)]
    [InlineData(30.0, 200.0, 500, false)]
    [InlineData(30.0, 200.0, 3000, true)]
    [InlineData(199.5, 200.0, null, false)]
    [InlineData(30.0, 0.0, null, true)]
    [InlineData(199.0, 200.0, null, false)]
    [InlineData(198.9, 200.0, null, true)]
    [InlineData(30.0, 200.0, 2000, false)]
    [InlineData(30.0, 200.0, 2001, true)]
    public void SelfPause(double time, double duration, int? sinceMs, bool expected)
    {
        TimeSpan? since = sinceMs.HasValue ? TimeSpan.FromMilliseconds(sinceMs.Value) : null;
        Assert.Equal(expected, PlayerRules.IsSelfPause(time, duration, since));
    }

    [Fact]
    public void RejectsNilUrl()
    {
        Assert.False(PlayerRules.IsAllowedMainFrameNavigation(null));
    }

    [Fact]
    public void TrustsOnlyMainFramePlayerOrigin()
    {
        Assert.True(PlayerRules.IsTrustedMessage(isMainFrame: true, scheme: "https", host: "music.youtube.com", port: 0));
        Assert.True(PlayerRules.IsTrustedMessage(isMainFrame: true, scheme: "https", host: "music.youtube.com", port: 443));
        Assert.False(PlayerRules.IsTrustedMessage(isMainFrame: false, scheme: "https", host: "music.youtube.com", port: 0));
        Assert.False(PlayerRules.IsTrustedMessage(isMainFrame: true, scheme: "https", host: "evil.example", port: 0));
        Assert.False(PlayerRules.IsTrustedMessage(isMainFrame: true, scheme: "http", host: "music.youtube.com", port: 0));
        Assert.False(PlayerRules.IsTrustedMessage(isMainFrame: true, scheme: "https", host: "music.youtube.com", port: 8443));
    }

    [Fact]
    public void WatchUrlShape()
    {
        Assert.Equal("https://music.youtube.com/watch?v=abc", PlayerRules.WatchUrl(VideoId.Create("abc")).AbsoluteUri);
        Assert.Equal("https://music.youtube.com/watch?v=abc&list=PL1", PlayerRules.WatchUrl(VideoId.Create("abc"), PlaylistId.Create("PL1")).AbsoluteUri);
    }

    [Fact]
    public void RecoverHasNoBridgeCall()
    {
        Assert.Null(PlayerRules.BridgeCall(new PlayerCommand.Recover(), []));
    }

    [Fact]
    public void LoadUrlForGuestIsWatchUrl()
    {
        Uri? url = PlayerRules.LoadUrl(VideoId.Create("abc"), PlaylistId.Create("PL1"), signedIn: false);
        Assert.Equal("https://music.youtube.com/watch?v=abc&list=PL1", url?.AbsoluteUri);
    }

    [Fact]
    public void LoadUrlForAccountGoesThroughSignin()
    {
        Uri? url = PlayerRules.LoadUrl(VideoId.Create("abc"), PlaylistId.Create("PL1"), signedIn: true);
        Assert.NotNull(url);
        Assert.Equal(
            "https://music.youtube.com/signin?action_handle_signin=true&authuser=0&skip_identity_prompt=true&next=/watch%3Fv%3Dabc%26list%3DPL1",
            url.AbsoluteUri);
        string[][] items = url.Query.TrimStart('?').Split('&').Select(item => item.Split('=', 2)).ToArray();
        Assert.Equal(["action_handle_signin", "authuser", "skip_identity_prompt", "next"], items.Select(item => item[0]));
        Assert.Equal("/watch?v=abc&list=PL1", Uri.UnescapeDataString(items[^1][1]));
        Assert.True(PlayerRules.IsAllowedMainFrameNavigation(url));
    }

    [Fact]
    public void LoadUrlForAChannelSignsInAsThatChannel()
    {
        Uri? url = PlayerRules.LoadUrl(VideoId.Create("abc"), null, signedIn: true, pageId: "123");
        Assert.NotNull(url);
        Assert.Equal(
            "https://music.youtube.com/signin?action_handle_signin=true&authuser=0&skip_identity_prompt=true&pageid=123&next=/watch%3Fv%3Dabc",
            url.AbsoluteUri);
        Assert.True(PlayerRules.IsAllowedMainFrameNavigation(url));
    }

    [Fact]
    public void AGuestNeverCarriesAPageId()
    {
        Uri? url = PlayerRules.LoadUrl(VideoId.Create("abc"), null, signedIn: false, pageId: "123");
        Assert.Equal("https://music.youtube.com/watch?v=abc", url?.AbsoluteUri);
    }

    [Theory]
    [InlineData("12a")]
    [InlineData("1&next=/evil")]
    [InlineData("")]
    public void APageIdThatIsNotDigitsBuildsNoUrl(string pageId)
    {
        Assert.Null(PlayerRules.LoadUrl(VideoId.Create("abc"), null, signedIn: true, pageId: pageId));
    }

    [Theory]
    [InlineData("a&list=evil")]
    [InlineData("a#b")]
    [InlineData("a=b")]
    [InlineData("")]
    [InlineData("a b")]
    public void BadIdsCannotReachTheWatchUrl(string id)
    {
        Assert.False(VideoId.TryCreate(id, out _));
        Assert.False(PlaylistId.TryCreate(id, out _));
    }

    [Fact]
    public void TooLongIdCannotReachTheWatchUrl()
    {
        string id = new('a', 65);
        Assert.False(VideoId.TryCreate(id, out _));
        Assert.False(PlaylistId.TryCreate(id, out _));
    }

    [Fact]
    public void ArtworkHosts()
    {
        Assert.True(PlayerRules.IsAllowedArtworkHost(new Uri("https://i.ytimg.com/a")));
        Assert.True(PlayerRules.IsAllowedArtworkHost(new Uri("https://lh3.googleusercontent.com/a")));
        Assert.True(PlayerRules.IsAllowedArtworkHost(new Uri("https://yt3.ggpht.com/a")));
        Assert.False(PlayerRules.IsAllowedArtworkHost(new Uri("http://i.ytimg.com/a")));
        Assert.False(PlayerRules.IsAllowedArtworkHost(new Uri("https://googleusercontent.com.evil.example/a")));
        Assert.False(PlayerRules.IsAllowedArtworkHost(new Uri("https://evilggpht.com/a")));
    }

    [Fact]
    public void ArtworkUrlAcceptsGstaticAndUpgradesProtocolRelative()
    {
        Assert.Equal("https://www.gstatic.com/a.png", PlayerRules.ArtworkUrl("https://www.gstatic.com/a.png")?.AbsoluteUri);
        Assert.Equal("https://lh3.googleusercontent.com/a", PlayerRules.ArtworkUrl("//lh3.googleusercontent.com/a")?.AbsoluteUri);
    }

    [Theory]
    [InlineData("https://evilgstatic.com/a.png")]
    [InlineData("//evil.example/a")]
    [InlineData("//lh3.googleusercontent.com@evil.example/a")]
    [InlineData("http://www.gstatic.com/a.png")]
    public void ArtworkUrlRejectsUntrusted(string raw)
    {
        Assert.Null(PlayerRules.ArtworkUrl(raw));
    }
}
