using System.Text.Json.Nodes;
using RutaWave.InnerTube.Tests.Support;
using RutaWave.Music.SharedKernel;
using Xunit;

namespace RutaWave.InnerTube.Tests;

public class ClientTransportTests
{
    private static readonly Step Ok = Step.Status(200, """{"responseContext":{}}""");
    private const string Visitor = "CgtTWU5USEVUSUMxMjM%3D";

    private static async Task<InnerTubeException?> CaptureFailureAsync(Script script)
    {
        try
        {
            await script.CreateClient().PostGuestAsync("browse", cancellationToken: TestContext.Current.CancellationToken);
            return null;
        }
        catch (InnerTubeException ex)
        {
            return ex;
        }
    }

    [Fact]
    public async Task NetworkErrorThenSuccessRetries()
    {
        Script script = new([Step.Fail(new HttpRequestException("timeout")), Ok]);
        await script.CreateClient().PostGuestAsync("browse", cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(2, script.Requests.Count);
    }

    [Fact]
    public async Task ReadRetries503TwiceAndSucceedsOnThirdAttemptWithSameRequest()
    {
        Script script = new([Step.Status(503, ""), Step.Status(503, ""), Ok]);
        await script.CreateClient().PostGuestAsync(
            "browse",
            new Dictionary<string, object?> { ["browseId"] = "FEmusic_home" },
            TestContext.Current.CancellationToken);

        Assert.Equal(3, script.Requests.Count);
        Assert.Equal(script.Requests[0].Uri, script.Requests[1].Uri);
        Assert.Equal(script.Requests[1].Uri, script.Requests[2].Uri);
        Assert.Equal(script.Requests[0].Body, script.Requests[1].Body);
        Assert.Equal(script.Requests[1].Body, script.Requests[2].Body);
    }

    [Fact]
    public async Task ServerErrorStopsAfterThreeAttempts()
    {
        Script script = new([Step.Status(503, "")]);
        InnerTubeException? error = await CaptureFailureAsync(script);
        Assert.NotNull(error);
        Assert.Equal(InnerTubeErrorKind.HttpStatus, error.Kind);
        Assert.Equal(503, error.StatusCode);
        Assert.Equal(InnerTubeClient.MaxAttempts, script.Requests.Count);
    }

    [Fact]
    public async Task Mutation503FailsImmediatelyWithoutRetrying()
    {
        Credentials creds = new(new EquatableList<SessionCookie>([new SessionCookie("SAPISID", "test", ".youtube.com")]));
        Script script = new([Step.Status(503, "")]);
        InnerTubeClient client = script.CreateClient(creds);

        InnerTubeException ex = await Assert.ThrowsAsync<InnerTubeException>(() =>
            client.MutateAsync("like/like", new Dictionary<string, object?>(), cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal(InnerTubeErrorKind.HttpStatus, ex.Kind);
        Assert.Equal(503, ex.StatusCode);
        Assert.Single(script.Requests);
    }

    [Fact]
    public async Task GuestMutationThrowsSignInRequiredWithoutSending()
    {
        Script script = new([Ok]);
        InnerTubeClient client = script.CreateClient(credentials: null);

        InnerTubeException ex = await Assert.ThrowsAsync<InnerTubeException>(() =>
            client.MutateAsync("like/like", cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal(InnerTubeErrorKind.SignInRequired, ex.Kind);
        Assert.Empty(script.Requests);
    }

    [Fact]
    public async Task MutationWithMismatchedIdentityThrowsIdentityChangedWithoutSending()
    {
        Credentials creds = new(new EquatableList<SessionCookie>([new SessionCookie("SAPISID", "test", ".youtube.com")]), PageId: "123");
        Script script = new([Ok]);
        InnerTubeClient client = script.CreateClient(creds);

        InnerTubeException ex = await Assert.ThrowsAsync<InnerTubeException>(() =>
            client.MutateAsync("like/like", accepting: c => c.PageId == "999", cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal(InnerTubeErrorKind.IdentityChanged, ex.Kind);
        Assert.Empty(script.Requests);
    }

    [Fact]
    public async Task OfflineMapsToNetwork()
    {
        Script script = new([Step.Fail(new HttpRequestException("offline"))]);
        InnerTubeException? error = await CaptureFailureAsync(script);
        Assert.NotNull(error);
        Assert.Equal(InnerTubeErrorKind.Network, error.Kind);
        Assert.Equal(RemoteFailure.Transient, error.RemoteFailure);
        Assert.Equal(3, script.Requests.Count);
    }

    [Theory]
    [InlineData(400)]
    [InlineData(403)]
    [InlineData(429)]
    public async Task PermanentStatusIsNotRetried(int status)
    {
        Script script = new([Step.Status(status, "")]);
        InnerTubeException? error = await CaptureFailureAsync(script);
        Assert.NotNull(error);
        Assert.Equal(InnerTubeErrorKind.HttpStatus, error.Kind);
        Assert.Equal(status, error.StatusCode);
        Assert.Single(script.Requests);
    }

    [Fact]
    public async Task UnauthorizedIsNotRetried()
    {
        Script script = new([Step.Status(401, "")]);
        InnerTubeException? error = await CaptureFailureAsync(script);
        Assert.NotNull(error);
        Assert.Equal(InnerTubeErrorKind.Unauthorized, error.Kind);
        Assert.Single(script.Requests);
    }

    [Fact]
    public async Task MalformedBodyIsNotRetried()
    {
        Script script = new([Step.Status(200, "not json")]);
        InnerTubeException? error = await CaptureFailureAsync(script);
        Assert.NotNull(error);
        Assert.Equal(InnerTubeErrorKind.UnexpectedResponse, error.Kind);
        Assert.Equal(RemoteFailure.UnreadableResponse, error.RemoteFailure);
        Assert.Single(script.Requests);
    }

    [Fact]
    public async Task CancellationDuringBackoffStopsRetrying()
    {
        Script script = new([Step.Fail(new HttpRequestException("timeout"))]);
        InnerTubeClient client = script.CreateClient(retryDelay: TimeSpan.FromSeconds(30));
        using CancellationTokenSource cts = new();

        Task task = client.PostGuestAsync("browse", cancellationToken: cts.Token);
        while (script.Requests.Count == 0)
        {
            await Task.Yield();
        }

        await cts.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
        Assert.Single(script.Requests);
    }

    [Fact]
    public async Task GuestPagingKeepsVisitorAndSendsToken()
    {
        GuestVisitor visitor = new();
        string first = $$"""
            {"responseContext":{"visitorData":"{{Visitor}}"},"contents":[{"known":"a"}]}
            """;
        Script script = new([Step.Status(200, first), Step.Status(200, """{"contents":[{"known":"c"}]}""")]);
        InnerTubeClient client = script.CreateClient(guestVisitor: visitor);

        await client.PostGuestAsync(
            "browse",
            new Dictionary<string, object?> { ["browseId"] = "FEmusic_home" },
            TestContext.Current.CancellationToken);
        await client.PostGuestAsync(
            "browse",
            new Dictionary<string, object?> { ["continuation"] = "next-token" },
            TestContext.Current.CancellationToken);

        CapturedRequest second = script.Requests[1];
        JsonNode? body = JsonNode.Parse(second.Body);
        Assert.Equal("next-token", body?["continuation"]?.GetValue<string>());
        Assert.False(string.IsNullOrEmpty(body?["context"]?["client"]?["clientVersion"]?.GetValue<string>()));
        Assert.Equal(Visitor, second.GetHeader("X-Goog-Visitor-Id"));
        foreach (string header in new[] { "Cookie", "Authorization", "X-Goog-AuthUser" })
        {
            Assert.Null(second.GetHeader(header));
        }
    }

    [Fact]
    public async Task SignedContinuationRequestCarriesTokenAndAuth()
    {
        SessionCookie[] cookies = [new("SAPISID", "v", ".youtube.com")];
        using HttpRequestMessage request = InnerTubeRequest.Make(
            "browse",
            new Dictionary<string, object?> { ["continuation"] = "t" },
            cookies,
            pageId: null,
            DateTimeOffset.UtcNow,
            InnerTubeLocale.Default,
            Script.TestUserAgent);

        Assert.StartsWith("SAPISIDHASH ", request.Headers.GetValues("Authorization").Single());
        Assert.Equal("0", request.Headers.GetValues("X-Goog-AuthUser").Single());
        byte[] bytes = await request.Content!.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        Assert.Equal("t", JsonNode.Parse(bytes)?["continuation"]?.GetValue<string>());
    }

    [Fact]
    public async Task ConnectAsGuestStoresVisitorData()
    {
        GuestVisitor visitor = new();
        Script script = new([Step.Status(200, $$$"""{"responseContext":{"visitorData":"{{{Visitor}}}"}}""")]);
        await script.CreateClient(guestVisitor: visitor).ConnectAsGuestAsync(TestContext.Current.CancellationToken);
        Assert.Equal(Visitor, visitor.GetSnapshot().Value);
    }

    [Fact]
    public async Task ConnectAsGuestThrowsWhenVisitorDataMissing()
    {
        Script script = new([Step.Status(200, """{"responseContext":{}}""")]);
        InnerTubeException ex = await Assert.ThrowsAsync<InnerTubeException>(() =>
            script.CreateClient().ConnectAsGuestAsync(TestContext.Current.CancellationToken));
        Assert.Equal(InnerTubeErrorKind.UnexpectedResponse, ex.Kind);
    }

    [Fact]
    public async Task RefreshClientVersionUpdatesVersionFromHtml()
    {
        ClientVersion version = new(new InMemoryClientVersionStore());
        const string html = """<script>ytcfg.set({"INNERTUBE_CLIENT_VERSION":"1.20270505.01.00"});</script>""";
        Script script = new([Step.Status(200, html)]);

        await script.CreateClient(clientVersion: version).RefreshClientVersionAsync(TestContext.Current.CancellationToken);

        Assert.Equal("1.20270505.01.00", version.Current);
    }
}
