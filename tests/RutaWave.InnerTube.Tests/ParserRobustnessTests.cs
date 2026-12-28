using System.Text;
using System.Text.Json.Nodes;
using RutaWave.Auth;
using RutaWave.InnerTube.Tests.Support;
using RutaWave.Music.Catalog;
using RutaWave.Music.Library;
using RutaWave.Music.SharedKernel;
using Xunit;

namespace RutaWave.InnerTube.Tests;

public sealed class ParserRobustnessTests
{
    private static readonly Credentials TestCredentials = new(
        new EquatableList<SessionCookie>([new SessionCookie("SAPISID", "test-sapisid", ".youtube.com", "/", null)]));

    private static JsonNode Parse(string json) => InnerTubeJson.ParseResponse(Encoding.UTF8.GetBytes(json));

    private static JsonObject FirstHistoryRow(JsonNode history) =>
        history["contents"]!["singleColumnBrowseResultsRenderer"]!["tabs"]![0]!["tabRenderer"]!["content"]!["sectionListRenderer"]!
            ["contents"]![0]!["musicShelfRenderer"]!["contents"]![0]!["musicResponsiveListItemRenderer"]!.AsObject();

    [Fact]
    public void HomeShelfWithObjectContentsHasNoItems()
    {
        var page = BrowseParser.Parse(Parse("""{"contents":{"sectionListRenderer":{"contents":[{"musicShelfRenderer":{"contents":{}}}]}}}"""));
        Assert.All(page.Shelves.Items, static shelf => Assert.Empty(shelf.Items));
    }

    [Fact]
    public void RowWithObjectBadgesIsNotExplicit()
    {
        JsonNode history = Fixture.Json("history");
        FirstHistoryRow(history)["badges"] = new JsonObject();
        var today = HistoryParser.Parse(history)[0];
        Assert.Equal(2, today.Entries.Count);
        Assert.False(today.Entries[0].Song.IsExplicit);
    }

    [Fact]
    public void SuggestionsWithStringContentsAreEmpty()
    {
        var suggestions = SuggestionsParser.Parse(Parse("""{"contents":"x"}"""));
        Assert.Empty(suggestions.Queries);
        Assert.Empty(suggestions.Items);
        Assert.Empty(suggestions.History);
    }

    [Fact]
    public async Task EditPlaylistWithObjectResultsAddsNoRows()
    {
        Script script = new([Step.Status(200, """{"status":"STATUS_SUCCEEDED","playlistEditResults":{}}""")]);
        var rows = await script.CreateClient(TestCredentials).EditPlaylistAsync(
            "VLPLabc",
            [new PlaylistEdit.Add(VideoId.Create("v1"))],
            TestContext.Current.CancellationToken);
        Assert.Empty(rows);
    }

    [Fact]
    public async Task FeedbackWithObjectResponsesIsUnexpected()
    {
        Script script = new([Step.Status(200, """{"feedbackResponses":{}}""")]);
        InnerTubeException ex = await Assert.ThrowsAsync<InnerTubeException>(
            () => script.CreateClient(TestCredentials).SendFeedbackAsync(["t"], pageId: null, TestContext.Current.CancellationToken));
        Assert.Equal(InnerTubeErrorKind.UnexpectedResponse, ex.Kind);
    }

    [Fact]
    public void HistoryWithObjectContentsHasNoDays()
    {
        Assert.Empty(HistoryParser.Parse(Parse("""{"contents":{"sectionListRenderer":{"contents":{}}}}""")));
    }

    [Fact]
    public void WatchNextWithObjectTabsIsUnexpected()
    {
        const string json =
            """{"contents":{"singleColumnMusicWatchNextResultsRenderer":{"tabbedRenderer":{"watchNextTabbedResultsRenderer":{"tabs":{}}}}}}""";
        InnerTubeException ex = Assert.Throws<InnerTubeException>(() => WatchNextParser.Parse(Parse(json)));
        Assert.Equal(InnerTubeErrorKind.UnexpectedResponse, ex.Kind);
    }

    [Theory]
    [InlineData("""{"accountItem":"x"}""")]
    [InlineData("""{"accountItem":null}""")]
    public void SwitcherItemOfTheWrongTypeIsDroppedAndIncomplete(string json)
    {
        AccountSwitcher switcher = AccountSwitcherParser.ParseAccountSwitcher(Parse(json));
        Assert.Empty(switcher.Identities);
        Assert.False(switcher.IsComplete);
    }

    [Fact]
    public void SwitcherIgnoresANonStringSigninUrl()
    {
        AccountSwitcher switcher = AccountSwitcherParser.ParseAccountSwitcher(Parse(
            """{"accountItem":{"accountName":{"simpleText":"T"},"a":{"signinUrl":5},"b":{"signinUrl":"/signin?authuser=0"}}}"""));
        Assert.Equal(["T"], switcher.Identities.Select(static identity => identity.Name));
        Assert.True(switcher.IsComplete);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("""{"responseContext":"x"}""")]
    public async Task GuestResponseWithoutAVisitorIsUnexpected(string body)
    {
        Script script = new([Step.Status(200, body)]);
        InnerTubeException ex = await Assert.ThrowsAsync<InnerTubeException>(
            () => script.CreateClient().ConnectAsGuestAsync(TestContext.Current.CancellationToken));
        Assert.Equal(InnerTubeErrorKind.UnexpectedResponse, ex.Kind);
    }

    [Theory]
    [InlineData("٣:٤٥")]
    [InlineData("3:45\n")]
    [InlineData("3:4٥")]
    public void DurationWithNonAsciiDigitsOrATrailingNewlineIsNotADuration(string text)
    {
        Assert.Null(ItemParser.ParseDuration(text));
    }

    [Fact]
    public void AsciiDurationStillParses()
    {
        Assert.Equal(TimeSpan.FromSeconds(3723), ItemParser.ParseDuration("1:02:03"));
    }

    [Fact]
    public void ResponseNestedDeeperThanTheDefaultLimitParses()
    {
        const int depth = 200;
        string json = string.Concat(Enumerable.Repeat("""{"a":""", depth)) + "1" + new string('}', depth);
        JsonNode? node = Parse(json);
        for (int i = 0; i < depth; i++)
        {
            node = node.Get("a");
        }

        Assert.Equal(1, node.AsDouble());
    }

    [Fact]
    public void TimedLyricsNestedDeeperThanTheDefaultLimitParse()
    {
        const int depth = 200;
        string deep = string.Concat(Enumerable.Repeat("[", depth)) + new string(']', depth);
        string json = TimedLyrics("""{"musicMessageModel":{},"unused":""" + deep + "}");
        Assert.Null(TimedLyricsParser.Parse(Encoding.UTF8.GetBytes(json)));
    }

    [Fact]
    public void TimedLyricsWithANullLineAreUnexpected()
    {
        string json = TimedLyrics("""{"timedLyricsModel":{"lyricsData":{"timedLyricsData":[null]}}}""");
        InnerTubeException ex = Assert.Throws<InnerTubeException>(() => TimedLyricsParser.Parse(Encoding.UTF8.GetBytes(json)));
        Assert.Equal(InnerTubeErrorKind.UnexpectedResponse, ex.Kind);
    }

    [Fact]
    public void RemovalTokenSkipsAMatchingMenuItemWithoutAToken()
    {
        JsonNode history = Fixture.Json("history");
        FirstHistoryRow(history)["menu"]!["menuRenderer"]!["items"]!.AsArray().Insert(
            0,
            JsonNode.Parse("""{"menuServiceItemRenderer":{"icon":{"iconType":"REMOVE_FROM_HISTORY"}}}"""));
        Assert.Equal("PLACEHOLDER_FEEDBACK_1", HistoryParser.Parse(history)[0].Entries[0].FeedbackToken);
    }

    [Fact]
    public void NullContentsIsUnexpectedNotMissing()
    {
        JsonNode json = Parse("""{"contents":null}""");
        Action[] parses =
        [
            () => AlbumParser.Parse(json),
            () => ArtistParser.Parse(json),
            () => PlaylistParser.Parse(json),
            () => PodcastParser.Parse(json),
        ];
        Assert.All(parses, static parse =>
            Assert.Equal(InnerTubeErrorKind.UnexpectedResponse, Assert.Throws<InnerTubeException>(parse).Kind));
    }

    private static string TimedLyrics(string model) =>
        """{"contents":{"elementRenderer":{"newElement":{"type":{"componentType":{"model":""" + model + "}}}}}}";
}
