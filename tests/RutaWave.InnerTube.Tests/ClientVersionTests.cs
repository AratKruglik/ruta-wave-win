using System.Text.Json.Nodes;
using RutaWave.InnerTube.Tests.Support;
using Xunit;

namespace RutaWave.InnerTube.Tests;

public class ClientVersionTests
{
    private static (ClientVersion Version, InMemoryClientVersionStore Store) CreateStore(string? cached = null)
    {
        InMemoryClientVersionStore store = new() { Value = cached };
        return (new ClientVersion(store), store);
    }

    [Fact]
    public void ExtractFindsVersionInPage()
    {
        const string html = """<script>ytcfg.set({"INNERTUBE_CLIENT_NAME":"WEB_REMIX","INNERTUBE_CLIENT_VERSION":"1.20270102.01.00"});</script>""";
        Assert.Equal("1.20270102.01.00", ClientVersion.ExtractFromPage(html));
    }

    [Fact]
    public void ExtractIgnoresPagesWithoutVersion()
    {
        Assert.Null(ClientVersion.ExtractFromPage("<html>consent</html>"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("1.2.3")]
    [InlineData("1.20261115.14.00\"")]
    [InlineData("1.20261115.14 .00")]
    [InlineData("1.20261115.14.00\n")]
    [InlineData("Ж")]
    public void ValidatedRejects(string raw)
    {
        Assert.Null(ClientVersion.Validated(raw));
    }

    [Fact]
    public void ValidatedRejectsOversizedString()
    {
        Assert.Null(ClientVersion.Validated("1.20261115.14.00" + new string('0', 40)));
    }

    [Fact]
    public void InitFallsBackToBuiltIn()
    {
        Assert.Equal(ClientVersion.BuiltIn, CreateStore().Version.Current);
        Assert.Equal(ClientVersion.BuiltIn, CreateStore("garbage").Version.Current);
    }

    [Fact]
    public void InitUsesValidCache()
    {
        Assert.Equal("1.20270102.01.00", CreateStore("1.20270102.01.00").Version.Current);
    }

    [Fact]
    public void AcceptValidUpdatesMemoryAndCache()
    {
        (ClientVersion version, InMemoryClientVersionStore store) = CreateStore();
        version.Accept("1.20270102.01.00");
        Assert.Equal("1.20270102.01.00", version.Current);
        Assert.Equal("1.20270102.01.00", store.Value);
    }

    [Fact]
    public void AcceptInvalidKeepsPrevious()
    {
        (ClientVersion version, InMemoryClientVersionStore store) = CreateStore("1.20270102.01.00");
        version.Accept("bad");
        version.Accept(null);
        Assert.Equal("1.20270102.01.00", version.Current);
        Assert.Equal("1.20270102.01.00", store.Value);
    }

    [Fact]
    public void PageRequestIsAnonymousGet()
    {
        using HttpRequestMessage request = InnerTubeRequest.MakePage(Script.TestUserAgent);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://music.youtube.com/", request.RequestUri?.AbsoluteUri);
        foreach (string header in new[] { "Cookie", "Authorization", "X-Goog-AuthUser", "X-Goog-Visitor-Id" })
        {
            Assert.False(request.Headers.Contains(header));
        }
    }

    [Fact]
    public async Task RequestBodyUsesCurrentVersion()
    {
        using HttpRequestMessage request = InnerTubeRequest.MakeGuest(
            "browse",
            body: null,
            visitorData: null,
            InnerTubeLocale.Default,
            Script.TestUserAgent,
            ClientVersion.Shared.Current);

        byte[] bytes = await request.Content!.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        JsonNode? parsed = JsonNode.Parse(bytes);
        Assert.Equal(ClientVersion.Shared.Current, parsed?["context"]?["client"]?["clientVersion"]?.GetValue<string>());
    }
}
