using System.Text.Json.Nodes;
using RutaWave.InnerTube.Tests.Support;
using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;
using Xunit;

namespace RutaWave.InnerTube.Tests;

// Fixtures carry no visitor data, so these tests never touch GuestVisitor.Shared and never assert on its header.
public sealed class DiscoveryClientTests
{
    private static readonly Credentials TestCredentials = new(
        new EquatableList<SessionCookie>([new SessionCookie("SAPISID", "test-sapisid", ".youtube.com", "/", null)]));

    private static JsonNode Body(CapturedRequest request)
    {
        Assert.NotNull(request.Body);
        return JsonNode.Parse(request.Body)!;
    }

    [Fact]
    public async Task GuestHomeSendsBrowseIdWithoutAuthAndParsesTheFixture()
    {
        Script script = new([Step.Fixture("home")]);
        BrowsePage home = await script.CreateClient().HomeAsync(cancellationToken: TestContext.Current.CancellationToken);
        CapturedRequest request = script.Requests[0];
        Assert.Equal("/youtubei/v1/browse", request.Uri?.AbsolutePath);
        Assert.Null(request.GetHeader("Authorization"));
        Assert.Null(request.GetHeader("Cookie"));
        JsonNode sent = Body(request);
        Assert.Equal("FEmusic_home", sent.Get("browseId").AsString());
        Assert.Null(sent.Get("params"));
        Assert.Equal(2, home.Shelves.Items.Count);
    }

    [Fact]
    public async Task HomeChipParamsAreSent()
    {
        Script script = new([Step.Fixture("home")]);
        _ = await script.CreateClient().HomeAsync("chip-params", TestContext.Current.CancellationToken);
        Assert.Equal("chip-params", Body(script.Requests[0]).Get("params").AsString());
    }

    [Fact]
    public async Task SignedInRequestIsSignedForTheChosenAccount()
    {
        Script script = new([Step.Fixture("home-signed-in")]);
        BrowsePage home = await script.CreateClient(TestCredentials).HomeAsync(cancellationToken: TestContext.Current.CancellationToken);
        CapturedRequest request = script.Requests[0];
        Assert.StartsWith("SAPISIDHASH ", request.GetHeader("Authorization"), StringComparison.Ordinal);
        Assert.Equal("0", request.GetHeader("X-Goog-AuthUser"));
        Assert.Equal(["Listen again", "Mixed for you"], home.Shelves.Items.Select(s => s.Title));
    }

    [Fact]
    public async Task UnauthorizedSurfacesForSignedRequests()
    {
        Script script = new([Step.Status(401, string.Empty)]);
        InnerTubeException ex = await Assert.ThrowsAsync<InnerTubeException>(
            () => script.CreateClient(TestCredentials).HomeAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(InnerTubeErrorKind.Unauthorized, ex.Kind);
    }

    [Fact]
    public async Task BrowseSendsTargetIdAndParams()
    {
        Script script = new([Step.Fixture("mood-category")]);
        BrowsePage page = await script.CreateClient().BrowseAsync(
            new BrowseTarget("FEmusic_moods_and_genres_category", "p1"),
            TestContext.Current.CancellationToken);
        JsonNode sent = Body(script.Requests[0]);
        Assert.Equal("FEmusic_moods_and_genres_category", sent.Get("browseId").AsString());
        Assert.Equal("p1", sent.Get("params").AsString());
        Assert.Equal("Chill", page.Title);
    }

    [Fact]
    public async Task BrowseContinuationSendsOnlyTheToken()
    {
        Script script = new([Step.Fixture("home-continuation")]);
        Page<Shelf> page = await script.CreateClient().BrowseContinuationAsync("tok", TestContext.Current.CancellationToken);
        JsonNode sent = Body(script.Requests[0]);
        Assert.Equal("tok", sent.Get("continuation").AsString());
        Assert.Null(sent.Get("browseId"));
        Assert.Equal(3, page.Items.Count);
        Assert.Equal("PLACEHOLDER_CONTINUATION_1", page.Continuation);
    }

    [Fact]
    public async Task ChartsSendsNestedFormDataForTheCountry()
    {
        Script script = new([Step.Fixture("charts")]);
        ChartsPage page = await script.CreateClient().ChartsAsync("US", TestContext.Current.CancellationToken);
        JsonNode sent = Body(script.Requests[0]);
        Assert.Equal("FEmusic_charts", sent.Get("browseId").AsString());
        Assert.Equal(["US"], sent.Get("formData").Get("selectedValues")?.AsArray()?.Select(v => v.AsString()));
        Assert.Equal("US", page.SelectedCountry);
    }

    [Fact]
    public async Task ChartsWithoutCountrySendsNoFormData()
    {
        Script script = new([Step.Fixture("charts")]);
        _ = await script.CreateClient().ChartsAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Null(Body(script.Requests[0]).Get("formData"));
    }

    [Fact]
    public async Task SearchSendsQueryAndFilterParams()
    {
        Script script = new([Step.Fixture("search-songs")]);
        SearchResults results = await script.CreateClient().SearchAsync("radiohead", "songs-params", TestContext.Current.CancellationToken);
        JsonNode sent = Body(script.Requests[0]);
        Assert.Equal("/youtubei/v1/search", script.Requests[0].Uri?.AbsolutePath);
        Assert.Equal("radiohead", sent.Get("query").AsString());
        Assert.Equal("songs-params", sent.Get("params").AsString());
        Assert.Equal(3, results.Items.Items.Count);
    }

    [Fact]
    public async Task SearchContinuationSendsOnlyTheToken()
    {
        Script script = new([Step.Fixture("search-songs-continuation")]);
        Page<MusicItem> page = await script.CreateClient().SearchContinuationAsync("tok", TestContext.Current.CancellationToken);
        JsonNode sent = Body(script.Requests[0]);
        Assert.Equal("tok", sent.Get("continuation").AsString());
        Assert.Null(sent.Get("query"));
        Assert.Equal(3, page.Items.Count);
    }

    [Fact]
    public async Task SuggestionsSendInput()
    {
        Script script = new([Step.Fixture("suggestions")]);
        SearchSuggestions suggestions = await script.CreateClient().SearchSuggestionsAsync("radi", TestContext.Current.CancellationToken);
        Assert.Equal("/youtubei/v1/music/get_search_suggestions", script.Requests[0].Uri?.AbsolutePath);
        Assert.Equal("radi", Body(script.Requests[0]).Get("input").AsString());
        Assert.Equal(3, suggestions.Queries.Count);
    }

    [Fact]
    public async Task PageWithoutExpectedRootThrows()
    {
        Script script = new([Step.Status(200, """{"contents":{}}""")]);
        InnerTubeException ex = await Assert.ThrowsAsync<InnerTubeException>(
            () => script.CreateClient().SearchAsync("x", cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(InnerTubeErrorKind.UnexpectedResponse, ex.Kind);
    }

    [Fact]
    public async Task LiveHomeAndSearch()
    {
        if (Environment.GetEnvironmentVariable("INNERTUBE_LIVE") != "1")
        {
            return;
        }

        using InnerTubeClient client = InnerTubeClient.Sessionless();
        BrowsePage home = await client.HomeAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.NotEmpty(home.Shelves.Items);
        SearchResults results = await client.SearchAsync("radiohead", cancellationToken: TestContext.Current.CancellationToken);
        Assert.NotNull(results.TopResult);
        Assert.NotEmpty(results.Items.Items);
    }
}
