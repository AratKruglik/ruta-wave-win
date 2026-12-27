using System.Text;
using System.Text.Json.Nodes;
using RutaWave.Auth;
using RutaWave.InnerTube.Tests.Support;
using RutaWave.Music.SharedKernel;
using Xunit;

namespace RutaWave.InnerTube.Tests;

public class AccountSwitcherTests
{
    private const string PersonalUrl = "/signin?action_handle_signin=true&authuser=0&next=%2F";

    private static string BrandUrl(string id, int authuser = 0) =>
        $"/signin?authuser={authuser}&pageid={id}&next=%2F";

    private static JsonNode Parse(string json) =>
        InnerTubeJson.ParseResponse(Encoding.UTF8.GetBytes(json));

    private static string Entry(
        string? name = "Test",
        string url = PersonalUrl,
        bool token = false,
        string? photo = null,
        string? handle = null)
    {
        List<string> parts = [];
        if (name is not null)
        {
            parts.Add($$""" "accountName":{"runs":[{"text":"{{name}}"}]} """);
        }

        if (handle is not null)
        {
            parts.Add($$""" "channelHandle":{"simpleText":"{{handle}}"} """);
        }

        if (photo is not null)
        {
            parts.Add($$""" "accountPhoto":{"thumbnails":[{"url":"{{photo}}"}]} """);
        }

        string tokens = (token ? """{"pageIdToken":{"pageId":"x"}},""" : "")
            + $$$"""{"accountSigninToken":{"signinUrl":"{{{url}}}"}}""";
        parts.Add($$$""" "serviceEndpoint":{"selectActiveIdentityEndpoint":{"supportedTokens":[{{{tokens}}}]}} """);
        return $$$"""{"accountItem":{ {{{string.Join(",", parts)}}} }}""";
    }

    private static EquatableList<AccountIdentity> Identities(params string[] items) =>
        AccountSwitcherParser.ParseAccountSwitcher(Parse($$"""{"a":[{{string.Join(",", items)}}]}""")).Identities;

    [Fact]
    public void PersonalFirstThenChannelsInResponseOrder()
    {
        EquatableList<AccountIdentity> result = Identities(
            Entry("Test Channel B", BrandUrl("222222222222222222222"), token: true),
            Entry("Test User", PersonalUrl, photo: "https://yt3.ggpht.com/p", handle: "@testuser"),
            Entry("Test Channel A", BrandUrl("111111111111111111111"), token: true));

        Assert.Equal(["Test User", "Test Channel B", "Test Channel A"], result.Select(i => i.Name));
        Assert.Equal([null, "222222222222222222222", "111111111111111111111"], result.Select(i => i.PageId));
        Assert.Equal(new Uri("https://yt3.ggpht.com/p"), result[0].AvatarUrl);
        Assert.Equal("personal", result[0].Id);
        Assert.Equal("222222222222222222222", result[1].Id);
    }

    [Fact]
    public void AListWithADroppedItemIsIncomplete()
    {
        JsonNode complete = Parse($$"""{"a":[{{Entry("Test User", PersonalUrl)}},{{Entry("Test Channel", BrandUrl("123"), token: true)}}]}""");
        Assert.True(AccountSwitcherParser.ParseAccountSwitcher(complete).IsComplete);

        JsonNode ambiguous = Parse($$"""{"a":[{{Entry("Test User", PersonalUrl)}},{{Entry("Test Channel", PersonalUrl, token: true)}}]}""");
        AccountSwitcher switcher = AccountSwitcherParser.ParseAccountSwitcher(ambiguous);
        Assert.Equal(["Test User"], switcher.Identities.Select(i => i.Name));
        Assert.False(switcher.IsComplete);
    }

    [Fact]
    public void ItemsUnderSiblingKeysComeOutInTheSameOrderEveryTime()
    {
        JsonNode json = Parse(
            $$"""{"z":{{Entry("Z", BrandUrl("1"), token: true)}},"a":{{Entry("A", BrandUrl("2"), token: true)}},"m":{{Entry("M", BrandUrl("3"), token: true)}}}""");
        Assert.Equal(["A", "M", "Z"], AccountSwitcherParser.ParseAccountSwitcher(json).Identities.Select(i => i.Name));
    }

    [Fact]
    public void EmptyWhenNoItems()
    {
        Assert.Empty(AccountSwitcherParser.ParseAccountSwitcher(Parse("""{"actions":[]}""")).Identities);
    }

    [Fact]
    public void DropsItemWithoutName()
    {
        Assert.Empty(Identities(Entry(name: null, url: PersonalUrl)));
        Assert.Empty(Identities(Entry(name: "", url: PersonalUrl)));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void DropsOtherGoogleAccounts(int authuser)
    {
        Assert.Empty(Identities(Entry(url: $"/signin?authuser={authuser}")));
        Assert.Empty(Identities(Entry(url: BrandUrl("123", authuser), token: true)));
    }

    [Theory]
    [InlineData("/signin")]
    [InlineData("/signin?authuser=")]
    [InlineData("/signin?authuser=abc")]
    [InlineData("/signin?authuser=-1")]
    public void DropsMissingOrInvalidAuthUser(string url)
    {
        Assert.Empty(Identities(Entry(url: url)));
    }

    [Fact]
    public void DropsConflictingAuthUser()
    {
        const string json = """{"accountItem":{"accountName":{"simpleText":"T"},"a":{"signinUrl":"/s?authuser=0"},"b":{"signinUrl":"/s?authuser=1"}}}""";
        Assert.Empty(AccountSwitcherParser.ParseAccountSwitcher(Parse(json)).Identities);
    }

    [Fact]
    public void KeepsRepeatedAgreeingUrls()
    {
        const string json = """{"accountItem":{"accountName":{"simpleText":"T"},"a":{"signinUrl":"/s?authuser=0&pageid=42"},"b":{"signinUrl":"/t?authuser=0&pageid=42"}}}""";
        Assert.Equal(["42"], AccountSwitcherParser.ParseAccountSwitcher(Parse(json)).Identities.Select(i => i.PageId));
    }

    [Fact]
    public void DropsConflictingPageId()
    {
        const string json = """{"accountItem":{"accountName":{"simpleText":"T"},"a":{"signinUrl":"/s?authuser=0&pageid=42"},"b":{"signinUrl":"/s?authuser=0&pageid=43"}}}""";
        Assert.Empty(AccountSwitcherParser.ParseAccountSwitcher(Parse(json)).Identities);
    }

    [Fact]
    public void DropsPageIdPresentInOnlyOneUrl()
    {
        const string json = """{"accountItem":{"accountName":{"simpleText":"T"},"a":{"signinUrl":"/s?authuser=0&pageid=42"},"b":{"signinUrl":"/s?authuser=0"}}}""";
        Assert.Empty(AccountSwitcherParser.ParseAccountSwitcher(Parse(json)).Identities);
    }

    [Theory]
    [InlineData("12a")]
    [InlineData("")]
    [InlineData("١٢٣")]
    [InlineData("12%0A")]
    [InlineData("12%0D%0A3")]
    [InlineData("-5")]
    [InlineData("1%202")]
    public void DropsInvalidPageId(string id)
    {
        Assert.Empty(Identities(Entry(url: BrandUrl(id), token: true)));
    }

    [Fact]
    public void DropsTokenWithoutPageIdParam()
    {
        Assert.Empty(Identities(Entry(url: PersonalUrl, token: true)));
    }

    [Fact]
    public void KeepsFirstPersonalProfile()
    {
        EquatableList<AccountIdentity> result = Identities(Entry("First", PersonalUrl), Entry("Second", PersonalUrl));
        Assert.Equal(["First"], result.Select(i => i.Name));
    }

    [Fact]
    public void DedupesChannelsByPageId()
    {
        EquatableList<AccountIdentity> result = Identities(
            Entry("First", BrandUrl("77"), token: true),
            Entry("Second", BrandUrl("77"), token: true));
        Assert.Equal(["First"], result.Select(i => i.Name));
    }

    [Theory]
    [InlineData("https://yt3.ggpht.com/a", true)]
    [InlineData("https://lh3.googleusercontent.com/a", true)]
    [InlineData("https://evil.example/a", false)]
    [InlineData("https://ggpht.com.evil.example/a", false)]
    [InlineData("http://yt3.ggpht.com/a", false)]
    public void AvatarAllowlist(string url, bool kept)
    {
        EquatableList<AccountIdentity> list = Identities(Entry(url: PersonalUrl, photo: url));
        Uri? avatar = list.Count > 0 ? list[0].AvatarUrl : null;
        Assert.Equal(kept, avatar is not null);
    }

    [Fact]
    public void ParsesWithXssiPrefix()
    {
        string body = ")]}'\n" + $$"""{"a":[{{Entry("Test User", PersonalUrl)}}]}""";
        Assert.Equal(["Test User"], AccountSwitcherParser.ParseAccountSwitcher(Parse(body)).Identities.Select(i => i.Name));
    }

    [Fact]
    public async Task FetchesTheSwitcherAsASignedGetWithoutAPageId()
    {
        SessionCookie[] cookies = [new("SAPISID", "test-sapisid", ".youtube.com")];
        string body = ")]}'" + $$"""{"a":[{{Entry("Test User", PersonalUrl)}},{{Entry("Test Channel", BrandUrl("123"), token: true)}}]}""";
        Script script = new([Step.Status(200, body)]);

        AccountSwitcher result = await script.CreateClient().AccountSwitcherAsync(cookies, TestContext.Current.CancellationToken);

        Assert.Equal([null, "123"], result.Identities.Select(i => i.PageId));
        Assert.True(result.IsComplete);
        CapturedRequest request = script.Requests[0];
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://music.youtube.com/getAccountSwitcherEndpoint", request.Uri?.AbsoluteUri);
        Assert.Null(request.Body);
        Assert.StartsWith("SAPISIDHASH ", request.GetHeader("Authorization"));
        Assert.Null(request.GetHeader("X-Goog-PageId"));
    }

    [Fact]
    public async Task TheAccountMenuOfAChannelCarriesItsPageId()
    {
        SessionCookie[] cookies = [new("SAPISID", "test-sapisid", ".youtube.com")];
        const string menu = """{"actions":[{"openPopupAction":{"popup":{"multiPageMenuRenderer":{"header":{"activeAccountHeaderRenderer":{"accountName":{"simpleText":"Test Channel"}}}}}}}]}""";
        Script script = new([Step.Status(200, menu)]);

        AccountInfo info = await script.CreateClient().AccountMenuAsync(cookies, "123", TestContext.Current.CancellationToken);

        Assert.Equal("Test Channel", info.Name);
        Assert.Equal("123", script.Requests[0].GetHeader("X-Goog-PageId"));
    }
}
