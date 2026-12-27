using System.Text.Json.Nodes;
using RutaWave.Auth;
using Xunit;

namespace RutaWave.InnerTube.Tests;

public class AccountParsingTests
{
    private const string MenuFull = """
        {"actions":[{"openPopupAction":{"popup":{"multiPageMenuRenderer":{"header":{"activeAccountHeaderRenderer":{
          "accountName":{"runs":[{"text":"Test User"}]},
          "channelHandle":{"runs":[{"text":"@testhandle"}]},
          "accountPhoto":{"thumbnails":[{"url":"https://yt3.ggpht.com/test-small"},{"url":"https://yt3.ggpht.com/test-avatar"}]}
        }}}}}}]}
        """;

    private const string MenuNameOnly = """
        {"actions":[{"openPopupAction":{"popup":{"multiPageMenuRenderer":{"header":{"activeAccountHeaderRenderer":{
          "accountName":{"simpleText":"Test User"}
        }}}}}}]}
        """;

    [Fact]
    public void ParsesFullAccountMenu()
    {
        AccountInfo info = AccountInfoParser.ParseAccountMenu(JsonNode.Parse(MenuFull)!);
        Assert.Equal("Test User", info.Name);
        Assert.Equal("@testhandle", info.Handle);
        Assert.Equal(new Uri("https://yt3.ggpht.com/test-avatar"), info.AvatarUrl);
    }

    [Theory]
    [InlineData("https://example.com/a.png")]
    [InlineData("file:///tmp/a.png")]
    [InlineData("http://yt3.ggpht.com/a.png")]
    [InlineData("https://evilggpht.com/a.png")]
    [InlineData("https://evilgstatic.com/a.png")]
    [InlineData("//evil.example/a")]
    [InlineData("//lh3.googleusercontent.com@evil.example/a")]
    public void RejectsDisallowedAvatarUrls(string url)
    {
        JsonNode photo = JsonNode.Parse($$"""{"thumbnails":[{"url":"{{url}}"}]}""")!;
        Assert.Null(InnerTubeJson.LastThumbnailUri(photo));
    }

    [Theory]
    [InlineData("https://www.gstatic.com/a.png", "https://www.gstatic.com/a.png")]
    [InlineData("//lh3.googleusercontent.com/a", "https://lh3.googleusercontent.com/a")]
    public void AcceptsGstaticAndProtocolRelativeUrls(string raw, string expected)
    {
        JsonNode photo = JsonNode.Parse($$"""{"thumbnails":[{"url":"{{raw}}"}]}""")!;
        Assert.Equal(new Uri(expected), InnerTubeJson.LastThumbnailUri(photo));
    }

    [Fact]
    public void ParsesNameOnlyAccountMenu()
    {
        AccountInfo info = AccountInfoParser.ParseAccountMenu(JsonNode.Parse(MenuNameOnly)!);
        Assert.Equal(new AccountInfo("Test User", null, null), info);
    }

    [Fact]
    public void AccountMenuWithoutNameThrows()
    {
        InnerTubeException ex = Assert.Throws<InnerTubeException>(() =>
            AccountInfoParser.ParseAccountMenu(JsonNode.Parse("{}")!));
        Assert.Equal(InnerTubeErrorKind.UnexpectedResponse, ex.Kind);
    }
}
