using System.Text.Json.Nodes;
using RutaWave.InnerTube.Tests.Support;
using RutaWave.Music.SharedKernel;
using Xunit;

namespace RutaWave.InnerTube.Tests;

public class GuestRequestTests
{
    private const string SyntheticVisitor = "CgtTWU5USEVUSUMxMjM%3D";

    [Fact]
    public async Task GuestRequestCarriesNoCredentials()
    {
        using HttpRequestMessage request = InnerTubeRequest.MakeGuest(
            "browse",
            new Dictionary<string, object?> { ["browseId"] = "FEmusic_home" },
            visitorData: null,
            new InnerTubeLocale("uk", "UA"),
            Script.TestUserAgent);

        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://music.youtube.com/youtubei/v1/browse?prettyPrint=false", request.RequestUri?.AbsoluteUri);
        foreach (string header in new[] { "Cookie", "Authorization", "X-Goog-AuthUser", "X-Goog-Visitor-Id" })
        {
            Assert.False(request.Headers.Contains(header));
        }

        Assert.Equal("https://music.youtube.com", request.Headers.GetValues("Origin").Single());
        Assert.Equal("https://music.youtube.com", request.Headers.GetValues("X-Origin").Single());
        Assert.Equal(Script.TestUserAgent, request.Headers.GetValues("User-Agent").Single());

        byte[] bytes = await request.Content!.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        JsonNode? body = JsonNode.Parse(bytes);
        Assert.Equal("FEmusic_home", body?["browseId"]?.GetValue<string>());
        Assert.Equal("WEB_REMIX", body?["context"]?["client"]?["clientName"]?.GetValue<string>());
        Assert.Equal("uk", body?["context"]?["client"]?["hl"]?.GetValue<string>());
        Assert.Equal("UA", body?["context"]?["client"]?["gl"]?.GetValue<string>());
        Assert.Null(body?["visitorData"]);
        Assert.Null(body?["context"]?["client"]?["visitorData"]);
    }

    [Fact]
    public void VisitorHeaderFollowsStoredValue()
    {
        GuestVisitor visitor = new();
        using HttpRequestMessage before = InnerTubeRequest.MakeGuest(
            "x", null, visitor.GetSnapshot().Value, InnerTubeLocale.Default, Script.TestUserAgent);
        Assert.False(before.Headers.Contains("X-Goog-Visitor-Id"));

        visitor.Accept(SyntheticVisitor, visitor.GetSnapshot().Generation);
        using HttpRequestMessage after = InnerTubeRequest.MakeGuest(
            "x", null, visitor.GetSnapshot().Value, InnerTubeLocale.Default, Script.TestUserAgent);
        Assert.Equal(SyntheticVisitor, after.Headers.GetValues("X-Goog-Visitor-Id").Single());
    }

    [Fact]
    public void GuestRequestDropsInvalidVisitor()
    {
        using HttpRequestMessage request = InnerTubeRequest.MakeGuest(
            "x", null, "a\r\nCookie: x", InnerTubeLocale.Default, Script.TestUserAgent);
        Assert.False(request.Headers.Contains("X-Goog-Visitor-Id"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("a\r\nb")]
    [InlineData("a b")]
    [InlineData("Жabc")]
    [InlineData("١٢٣")]
    public void RejectsInvalid(string raw)
    {
        Assert.Null(GuestVisitor.Validated(raw));
    }

    [Fact]
    public void RejectsOversizedVisitor()
    {
        Assert.Null(GuestVisitor.Validated(new string('a', 513)));
    }

    [Theory]
    [InlineData(SyntheticVisitor)]
    [InlineData("abc_-=")]
    public void AcceptsValid(string raw)
    {
        Assert.Equal(raw, GuestVisitor.Validated(raw));
    }

    [Fact]
    public void AcceptsMaxLengthVisitor()
    {
        string raw = new('a', 512);
        Assert.Equal(raw, GuestVisitor.Validated(raw));
    }

    [Fact]
    public void InvalidAcceptKeepsPrevious()
    {
        GuestVisitor visitor = new();
        visitor.Accept(SyntheticVisitor, 0);
        visitor.Accept("bad value", 0);
        visitor.Accept(null, 0);
        Assert.Equal(SyntheticVisitor, visitor.GetSnapshot().Value);
    }

    [Fact]
    public void StaleGenerationIsDropped()
    {
        GuestVisitor visitor = new();
        int stale = visitor.GetSnapshot().Generation;
        visitor.Accept(SyntheticVisitor, stale);
        visitor.Reset();
        Assert.Null(visitor.GetSnapshot().Value);
        visitor.Accept(SyntheticVisitor, stale);
        Assert.Null(visitor.GetSnapshot().Value);
    }

    [Fact]
    public void AuthenticatedRequestHasNoVisitorHeader()
    {
        SessionCookie[] cookies = [new("SAPISID", "test-root", ".youtube.com")];
        using HttpRequestMessage request = InnerTubeRequest.Make(
            "x", null, cookies, null, DateTimeOffset.FromUnixTimeSeconds(1_700_000_000), InnerTubeLocale.Default, Script.TestUserAgent);
        Assert.False(request.Headers.Contains("X-Goog-Visitor-Id"));
        Assert.True(request.Headers.Contains("Authorization"));
    }

    [Fact]
    public void LastValidVisitorWins()
    {
        GuestVisitor visitor = new();
        visitor.Accept("first", 0);
        visitor.Accept("second", 0);
        Assert.Equal("second", visitor.GetSnapshot().Value);
    }

    [Fact]
    public void EachResetAdvancesGeneration()
    {
        GuestVisitor visitor = new();
        visitor.Reset();
        visitor.Reset();
        Assert.Equal(2, visitor.GetSnapshot().Generation);
    }

    [Fact]
    public void GuestRequestIgnoresAmbientSessionCookies()
    {
        SessionCookie[] cookies = [new("SAPISID", "test-root", ".youtube.com")];
        using HttpRequestMessage signed = InnerTubeRequest.Make(
            "browse", null, cookies, null, DateTimeOffset.FromUnixTimeSeconds(1_700_000_000), InnerTubeLocale.Default, Script.TestUserAgent);
        using HttpRequestMessage guest = InnerTubeRequest.MakeGuest(
            "browse", null, SyntheticVisitor, InnerTubeLocale.Default, Script.TestUserAgent);
        Assert.Equal("0", signed.Headers.GetValues("X-Goog-AuthUser").Single());
        foreach (string header in new[] { "Cookie", "Authorization", "X-Goog-AuthUser" })
        {
            Assert.False(guest.Headers.Contains(header));
        }
    }

    [Fact]
    public async Task MobileGuestRequestLooksLikeTheAndroidAppAndCarriesNothingElse()
    {
        using HttpRequestMessage request = InnerTubeRequest.MakeMobileGuest(
            "browse",
            new Dictionary<string, object?> { ["browseId"] = "MPLYt_x" },
            new InnerTubeLocale("uk", "UA"));

        byte[] bytes = await request.Content!.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        JsonNode? body = JsonNode.Parse(bytes);
        Assert.Equal("ANDROID_MUSIC", body?["context"]?["client"]?["clientName"]?.GetValue<string>());
        Assert.False(string.IsNullOrEmpty(body?["context"]?["client"]?["clientVersion"]?.GetValue<string>()));
        Assert.Equal("MPLYt_x", body?["browseId"]?.GetValue<string>());
        Assert.StartsWith("com.google.android.apps.youtube.music/", string.Join(" ", request.Headers.GetValues("User-Agent")));
        foreach (string header in new[] { "Cookie", "Authorization", "X-Goog-AuthUser", "X-Goog-Visitor-Id", "Origin", "X-Origin" })
        {
            Assert.False(request.Headers.Contains(header));
        }
    }

    [Fact]
    public void MobileGuestRequestIgnoresAmbientSessionCookies()
    {
        SessionCookie[] cookies = [new("SAPISID", "test-root", ".youtube.com")];
        using HttpRequestMessage signed = InnerTubeRequest.Make(
            "browse", null, cookies, null, DateTimeOffset.FromUnixTimeSeconds(1_700_000_000), InnerTubeLocale.Default, Script.TestUserAgent);
        using HttpRequestMessage mobile = InnerTubeRequest.MakeMobileGuest("browse", null, InnerTubeLocale.Default);
        Assert.Equal("0", signed.Headers.GetValues("X-Goog-AuthUser").Single());
        foreach (string header in new[] { "Cookie", "Authorization", "X-Goog-AuthUser" })
        {
            Assert.False(mobile.Headers.Contains(header));
        }
    }
}
