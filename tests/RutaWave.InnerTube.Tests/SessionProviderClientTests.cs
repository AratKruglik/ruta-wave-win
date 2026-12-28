using System.Net;
using RutaWave.InnerTube.Tests.Support;
using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;
using Xunit;

namespace RutaWave.InnerTube.Tests;

public sealed class SessionProviderClientTests
{
    private static readonly Credentials SignedIn = new(
        new EquatableList<SessionCookie>([new SessionCookie("SAPISID", "test-sapisid", ".youtube.com", "/", null)]));

    private static bool IsSigned(CapturedRequest request) =>
        request.GetHeader("Authorization")?.StartsWith("SAPISIDHASH", StringComparison.Ordinal) == true;

    [Fact]
    public async Task TheSessionIsReadOnEveryCallNotAtInit()
    {
        Script script = new([Step.Fixture("home")]);
        StubSession session = new();
        InnerTubeClient client = script.CreateClient(session);
        await client.HomeAsync(cancellationToken: TestContext.Current.CancellationToken);
        session.Credentials = SignedIn;
        await client.HomeAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Null(script.Requests[0].GetHeader("Authorization"));
        Assert.True(IsSigned(script.Requests[1]));
    }

    [Fact]
    public async Task AChannelSessionSendsItsPageIdOnReadsAndMutations()
    {
        Script script = new([Step.Fixture("home"), Step.Status(200, "{}")]);
        InnerTubeClient client = script.CreateClient(SignedIn with { PageId = "123456789012345678901" });
        await client.HomeAsync(cancellationToken: TestContext.Current.CancellationToken);
        await client.RateVideoAsync(VideoId.Create("v"), Rating.Like, TestContext.Current.CancellationToken);
        Assert.Equal(
            ["123456789012345678901", "123456789012345678901"],
            script.Requests.Select(request => request.GetHeader("X-Goog-PageId")));
        Assert.All(script.Requests, request => Assert.Equal("0", request.GetHeader("X-Goog-AuthUser")));
    }

    [Fact]
    public async Task ThePersonalProfileSendsNoPageId()
    {
        Script script = new([Step.Fixture("home")]);
        await script.CreateClient(SignedIn).HomeAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Null(script.Requests[0].GetHeader("X-Goog-PageId"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("12a")]
    [InlineData("1\r\nX-Evil: y")]
    [InlineData("١٢٣")]
    public async Task APageIdThatIsNotASCIIDigitsIsNotSent(string pageId)
    {
        Script script = new([Step.Fixture("home")]);
        await script.CreateClient(SignedIn with { PageId = pageId })
            .HomeAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Null(script.Requests[0].GetHeader("X-Goog-PageId"));
    }

    [Fact]
    public async Task AGuestMutationThrowsBeforeAnyRequest()
    {
        Script script = new([Step.Status(200, "{}")]);
        InnerTubeException ex = await Assert.ThrowsAsync<InnerTubeException>(
            () => script.CreateClient().RateVideoAsync(VideoId.Create("v"), Rating.Like, TestContext.Current.CancellationToken));
        Assert.Equal(InnerTubeErrorKind.SignInRequired, ex.Kind);
        Assert.Empty(script.Requests);
    }

    [Fact]
    public async Task SidebarPlaylistsSendsBothRequestsAsTheSameSession()
    {
        Script script = new([Step.Fixture("guide-guest"), Step.Fixture("library-playlists")]);
        await script.CreateClient(SignedIn).SidebarPlaylistsAsync(TestContext.Current.CancellationToken);
        Assert.Equal(
            ["/youtubei/v1/guide", "/youtubei/v1/browse"],
            script.Requests.Select(request => request.Uri?.AbsolutePath));
        Assert.All(script.Requests, request => Assert.True(IsSigned(request)));
    }

    [Fact]
    public async Task AGuestMutationWithABadArgumentIsInvalidNotSignInRequired()
    {
        Script script = new([Step.Status(200, "{}")]);
        InnerTubeException ex = await Assert.ThrowsAsync<InnerTubeException>(
            () => script.CreateClient().DeletePlaylistAsync("LM", TestContext.Current.CancellationToken));
        Assert.Equal(InnerTubeErrorKind.InvalidArgument, ex.Kind);
        Assert.Empty(script.Requests);
    }

    [Fact]
    public async Task SessionlessBehavesAsAGuest()
    {
        using InnerTubeClient client = InnerTubeClient.Sessionless();
        InnerTubeException ex = await Assert.ThrowsAsync<InnerTubeException>(
            () => client.RateVideoAsync(VideoId.Create("v"), Rating.Like, TestContext.Current.CancellationToken));
        Assert.Equal(InnerTubeErrorKind.SignInRequired, ex.Kind);
    }

    [Fact]
    public async Task ARetryReusesTheSnapshotEvenIfTheSessionChangesBetweenAttempts()
    {
        StubSession session = new();
        byte[] home = Fixture.Data("home");
        List<string?> seen = [];
        InnerTubeClient client = new(
            session,
            transport: (request, _) =>
            {
                int attempt;
                lock (seen)
                {
                    seen.Add(request.Headers.TryGetValues("Authorization", out IEnumerable<string>? values) ? string.Join(", ", values) : null);
                    attempt = seen.Count;
                }

                session.Credentials = SignedIn;
                return Task.FromResult(attempt == 1
                    ? (HttpStatusCode.ServiceUnavailable, Array.Empty<byte>())
                    : (HttpStatusCode.OK, home));
            },
            retryDelay: TimeSpan.Zero);
        await client.HomeAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal([null, null], seen);
    }
}
