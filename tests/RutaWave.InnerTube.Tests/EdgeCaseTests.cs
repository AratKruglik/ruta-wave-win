using System.Text.Json.Nodes;
using RutaWave.Auth;
using RutaWave.Music.SharedKernel;
using Xunit;

namespace RutaWave.InnerTube.Tests;

public class JsonValueEdgeTests
{
    [Fact]
    public void TopLevelScalarsAndEmptyContainers()
    {
        Assert.Null(JsonNode.Parse("null"));
        Assert.Equal("s", JsonNode.Parse("\"s\"").AsString());
        Assert.Empty(Assert.IsType<JsonArray>(JsonNode.Parse("[]")));
        Assert.Empty(Assert.IsType<JsonObject>(JsonNode.Parse("{}")));
    }

    [Fact]
    public void StringsThatLookLikeOtherTypesStayStrings()
    {
        JsonNode? value = JsonNode.Parse("""{"a":"true","b":"1","c":"null"}""");
        Assert.Equal("true", value.Get("a").AsString());
        Assert.Null(value.Get("b").AsDouble());
        Assert.Null(value.Get("c").AsBool());
    }

    [Fact]
    public void NegativeIndexAndNullAccess()
    {
        JsonNode? value = JsonNode.Parse("""{"a":[1],"n":null}""");
        Assert.Null(value.Get("a").At(-1));
        Assert.Null(value.Get("n").Get("x"));
        Assert.Null(value.Get("n").AsString());
    }

    [Fact]
    public void UnicodeAndEscapesSurvive()
    {
        Assert.Equal("Ж \"q\"", JsonNode.Parse("""{"k":"Ж \"q\""}""").Get("k").AsString());
    }

    [Fact]
    public void MalformedJSONThrows()
    {
        Assert.ThrowsAny<Exception>(() => JsonNode.Parse("{"));
        Assert.ThrowsAny<Exception>(() => JsonNode.Parse(string.Empty));
    }
}

public class SapisidHashEdgeTests
{
    private const string Origin = "https://music.youtube.com";
    private const string Sha1OfEmptySapisid = "0eb41bc5ca54cb1b817a11d7817b406798ea2ab5";

    [Fact]
    public void EachInputChangesTheDigest()
    {
        string baseline = SapisidHash.Make("a", 1, Origin);
        Assert.NotEqual(baseline, SapisidHash.Make("b", 1, Origin));
        Assert.NotEqual(baseline, SapisidHash.Make("a", 2, Origin));
        Assert.NotEqual(baseline, SapisidHash.Make("a", 1, "https://www.youtube.com"));
    }

    [Fact]
    public void ZeroTimestampAndEmptySapisidKeepFormat()
    {
        foreach (string hash in new[] { SapisidHash.Make(string.Empty, 0, Origin), SapisidHash.Make("Ж/+=", 0, Origin) })
        {
            Assert.Matches("^0_[0-9a-f]{40}$", hash);
        }
    }

    // printf '%s' '0  https://music.youtube.com' | shasum -a 1
    [Fact]
    public void EmptySapisidMatchesIndependentVector()
    {
        Assert.Equal($"0_{Sha1OfEmptySapisid}", SapisidHash.Make(string.Empty, 0, Origin));
    }
}

public class RequestEdgeTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1_700_000_000);
    private static readonly InnerTubeLocale En = new("en", "US");
    private static readonly SessionCookie[] Base = [new("SAPISID", "test-root", ".youtube.com")];

    private static HttpRequestMessage Make(
        IReadOnlyList<SessionCookie> cookies,
        IReadOnlyDictionary<string, object?>? body = null,
        InnerTubeLocale? locale = null) =>
        InnerTubeRequest.Make("x", body, cookies, pageId: null, Now, locale ?? En);

    private static async Task<JsonNode?> BodyOf(HttpRequestMessage request) =>
        JsonNode.Parse(await request.Content!.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));

    [Fact]
    public void UserAgentAndContentType()
    {
        using HttpRequestMessage request = Make(Base);
        Assert.Equal("application/json", request.Content?.Headers.ContentType?.MediaType);
        Assert.Equal(SignInRules.UserAgent, string.Join(" ", request.Headers.GetValues("User-Agent")));
    }

    [Fact]
    public void BareYoutubeDomainSAPISIDIsAccepted()
    {
        using HttpRequestMessage request = Make([new SessionCookie("SAPISID", "test-bare", "youtube.com")]);
        string expected = SapisidHash.Make("test-bare", 1_700_000_000, InnerTubeRequest.Origin);
        Assert.Equal($"SAPISIDHASH {expected}", request.Headers.GetValues("Authorization").Single());
    }

    [Fact]
    public void EmptyCookieListThrows()
    {
        InnerTubeException ex = Assert.Throws<InnerTubeException>(() => Make([]));
        Assert.Equal(InnerTubeErrorKind.MissingSapisid, ex.Kind);
    }

    [Fact]
    public void CookieExpiringExactlyNowIsDropped()
    {
        using HttpRequestMessage request = Make([.. Base, new SessionCookie("EDGE", "test-edge", ".youtube.com", Expires: Now)]);
        Assert.DoesNotContain("test-edge", request.Headers.GetValues("Cookie").Single());
    }

    [Fact]
    public void FutureExpiryAndSessionCookiesAreKept()
    {
        using HttpRequestMessage request = Make(
            [.. Base, new SessionCookie("FUT", "test-future", ".youtube.com", Expires: Now.AddSeconds(3600))]);
        string header = request.Headers.GetValues("Cookie").Single();
        Assert.Contains("FUT=test-future", header);
        Assert.Contains("SAPISID=test-root", header);
    }

    [Fact]
    public void AuthUserHeaderIsAlwaysZero()
    {
        using HttpRequestMessage request = Make(Base);
        Assert.Equal("0", request.Headers.GetValues("X-Goog-AuthUser").Single());
    }

    [Fact]
    public async Task LanguageOnlyLocaleKeepsDefaultRegion()
    {
        using HttpRequestMessage request = Make(Base, locale: new InnerTubeLocale("de", string.Empty));
        JsonNode? client = (await BodyOf(request)).Get("context").Get("client");
        Assert.Equal("de", client.Get("hl").AsString());
        Assert.Equal("US", client.Get("gl").AsString());
    }

    [Fact]
    public async Task ContextCannotBeOverriddenByBody()
    {
        using HttpRequestMessage request = Make(Base, new Dictionary<string, object?> { ["context"] = "evil" });
        JsonNode? body = await BodyOf(request);
        Assert.Equal("WEB_REMIX", body.Get("context").Get("client").Get("clientName").AsString());
    }
}

public class ParsingEdgeTests
{
    private static JsonNode Menu(string header) =>
        JsonNode.Parse(
            """{"actions":[{"openPopupAction":{"popup":{"multiPageMenuRenderer":{"header":{"activeAccountHeaderRenderer":"""
            + header
            + "}}}}}]}")!;

    private static void AssertUnexpected(JsonNode? menu)
    {
        InnerTubeException ex = Assert.Throws<InnerTubeException>(() => AccountInfoParser.ParseAccountMenu(menu!));
        Assert.Equal(InnerTubeErrorKind.UnexpectedResponse, ex.Kind);
    }

    [Fact]
    public void MalformedMenusThrow()
    {
        foreach (string json in new[] { """{"actions":[]}""", """{"actions":"x"}""", "[]", "null" })
        {
            AssertUnexpected(JsonNode.Parse(json));
        }

        AssertUnexpected(Menu("""{"accountName":{"runs":[]}}"""));
        AssertUnexpected(Menu("""{"accountName":{"runs":[{"text":5}]}}"""));
        AssertUnexpected(Menu("""{"accountName":"plain"}"""));
    }

    [Fact]
    public void EmptyThumbnailsAndInvalidURLGiveNoAvatar()
    {
        AccountInfo empty = AccountInfoParser.ParseAccountMenu(Menu("""{"accountName":{"simpleText":"T"},"accountPhoto":{"thumbnails":[]}}"""));
        AccountInfo wrongType = AccountInfoParser.ParseAccountMenu(Menu("""{"accountName":{"simpleText":"T"},"accountPhoto":{"thumbnails":[{"url":5}]}}"""));
        Assert.Null(empty.AvatarUrl);
        Assert.Null(wrongType.AvatarUrl);
    }

    [Fact]
    public void HandleWithEmptyRunsIsNull()
    {
        AccountInfo info = AccountInfoParser.ParseAccountMenu(Menu("""{"accountName":{"simpleText":"T"},"channelHandle":{"runs":[]}}"""));
        Assert.Null(info.Handle);
    }
}
