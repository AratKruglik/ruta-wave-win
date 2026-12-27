using System.Text.Json.Nodes;
using RutaWave.Music.SharedKernel;
using Xunit;

namespace RutaWave.InnerTube.Tests;

public class InnerTubeRequestTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1_700_000_000);
    private const string TestUserAgent = "RutaWaveTest/1.0";

    private static readonly SessionCookie[] Cookies =
    [
        new("SAPISID", "test-root", ".youtube.com"),
        new("SAPISID", "test-music", "music.youtube.com"),
        new("SID", "test-sid", ".youtube.com"),
        new("OLD", "test-old", ".youtube.com", Expires: Now.AddSeconds(-10)),
        new("GOOG", "test-google", ".google.com"),
    ];

    [Fact]
    public async Task BuildsRequestLineAndBody()
    {
        using HttpRequestMessage request = InnerTubeRequest.Make(
            "account/account_menu",
            body: null,
            Cookies,
            pageId: null,
            Now,
            new InnerTubeLocale("uk", "UA"),
            TestUserAgent);

        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://music.youtube.com/youtubei/v1/account/account_menu?prettyPrint=false", request.RequestUri?.AbsoluteUri);

        byte[] bytes = await request.Content!.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        JsonNode? client = JsonNode.Parse(bytes)?["context"]?["client"];
        Assert.Equal("WEB_REMIX", client?["clientName"]?.GetValue<string>());
        Assert.False(string.IsNullOrEmpty(client?["clientVersion"]?.GetValue<string>()));
        Assert.Equal("uk", client?["hl"]?.GetValue<string>());
        Assert.Equal("UA", client?["gl"]?.GetValue<string>());
    }

    [Fact]
    public async Task FallsBackToEnglishUS()
    {
        using HttpRequestMessage request = InnerTubeRequest.Make(
            "x",
            body: null,
            Cookies,
            pageId: null,
            Now,
            new InnerTubeLocale("", ""),
            TestUserAgent);

        byte[] bytes = await request.Content!.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        JsonNode? client = JsonNode.Parse(bytes)?["context"]?["client"];
        Assert.Equal("en", client?["hl"]?.GetValue<string>());
        Assert.Equal("US", client?["gl"]?.GetValue<string>());
    }

    [Fact]
    public async Task MergesExtraBodyFields()
    {
        using HttpRequestMessage request = InnerTubeRequest.Make(
            "x",
            new Dictionary<string, object?> { ["requestType"] = "R" },
            Cookies,
            pageId: null,
            Now,
            new InnerTubeLocale("en", "US"),
            TestUserAgent);

        byte[] bytes = await request.Content!.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        JsonNode? body = JsonNode.Parse(bytes);
        Assert.Equal("R", body?["requestType"]?.GetValue<string>());
        Assert.NotNull(body?["context"]);
    }

    [Fact]
    public void SetsAuthHeadersFromRootSAPISID()
    {
        using HttpRequestMessage request = InnerTubeRequest.Make(
            "x",
            body: null,
            Cookies,
            pageId: null,
            Now,
            new InnerTubeLocale("en", "US"),
            TestUserAgent);

        string expected = SapisidHash.Make("test-root", 1_700_000_000, "https://music.youtube.com");
        Assert.Equal($"SAPISIDHASH {expected}", request.Headers.GetValues("Authorization").Single());
        Assert.Equal("0", request.Headers.GetValues("X-Goog-AuthUser").Single());
        Assert.Equal("https://music.youtube.com", request.Headers.GetValues("Origin").Single());
        Assert.Equal("https://music.youtube.com", request.Headers.GetValues("X-Origin").Single());
        Assert.Equal(TestUserAgent, request.Headers.GetValues("User-Agent").Single());
    }

    [Fact]
    public void CookieHeaderDropsExpiredAndForeignDomains()
    {
        using HttpRequestMessage request = InnerTubeRequest.Make(
            "x",
            body: null,
            Cookies,
            pageId: null,
            Now,
            new InnerTubeLocale("en", "US"),
            TestUserAgent);

        string header = request.Headers.GetValues("Cookie").Single();
        Assert.Contains("SID=test-sid", header);
        Assert.DoesNotContain("test-old", header);
        Assert.DoesNotContain("test-google", header);
    }

    [Fact]
    public void ThrowsWithoutRootSAPISID()
    {
        SessionCookie[] onlyMusic = [new("SAPISID", "test-music", "music.youtube.com")];
        InnerTubeException ex = Assert.Throws<InnerTubeException>(() =>
            InnerTubeRequest.Make("x", null, onlyMusic, null, Now, new InnerTubeLocale("en", "US"), TestUserAgent));
        Assert.Equal(InnerTubeErrorKind.MissingSapisid, ex.Kind);
    }

    [Fact]
    public async Task NestedBodyIsSerialized()
    {
        Dictionary<string, object?> body = new()
        {
            ["formData"] = new Dictionary<string, object?>
            {
                ["selectedValues"] = new[] { "US" },
            },
        };

        using HttpRequestMessage request = InnerTubeRequest.MakeGuest(
            "browse",
            body,
            visitorData: null,
            new InnerTubeLocale("en", "US"),
            TestUserAgent);

        byte[] bytes = await request.Content!.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        JsonNode? parsed = JsonNode.Parse(bytes);
        Assert.Equal("US", parsed?["formData"]?["selectedValues"]?[0]?.GetValue<string>());
    }

    [Fact]
    public void BodyThatIsNotJsonThrowsInsteadOfCrashing()
    {
        InnerTubeException ex = Assert.Throws<InnerTubeException>(() =>
            InnerTubeRequest.MakeGuest(
                "browse",
                new Dictionary<string, object?> { ["x"] = double.NaN },
                visitorData: null,
                new InnerTubeLocale("en", "US"),
                TestUserAgent));
        Assert.Equal(InnerTubeErrorKind.UnexpectedResponse, ex.Kind);
    }
}
