using System.Net;
using System.Text;
using RutaWave.Music.SharedKernel;
using Xunit;

namespace RutaWave.InnerTube.Tests;

internal sealed class ReportingSession : ISessionProvider
{
    private readonly Lock _lock = new();
    private Credentials? _current;
    private readonly bool _endsSession;
    private readonly List<IReadOnlyList<string>> _reported = [];

    public ReportingSession(Credentials? current, bool endsSession = true)
    {
        _current = current;
        _endsSession = endsSession;
    }

    public IReadOnlyList<IReadOnlyList<string>> Reported
    {
        get
        {
            lock (_lock)
            {
                return [.. _reported];
            }
        }
    }

    public void ReplaceWith(string value)
    {
        lock (_lock)
        {
            _current = MakeCredentials(value);
        }
    }

    public Task<Credentials?> CurrentCredentialsAsync(CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            return Task.FromResult(_current);
        }
    }

    public Task<bool> ExpireSessionAsync(IReadOnlyList<SessionCookie> cookies, CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            _reported.Add(cookies.Select(c => c.Value).ToList());
        }

        return Task.FromResult(_endsSession);
    }

    public static Credentials MakeCredentials(string value) =>
        new(new EquatableList<SessionCookie>([new SessionCookie("SAPISID", value, ".youtube.com")]));

    public static ReportingSession SignedIn(bool endsSession = true) =>
        new(MakeCredentials("old"), endsSession);

    public InnerTubeClient CreateClient(HttpStatusCode status, Action? whileInFlight = null) =>
        new(
            session: this,
            transport: (_, _) =>
            {
                whileInFlight?.Invoke();
                return Task.FromResult((status, Encoding.UTF8.GetBytes("{}")));
            },
            retryDelay: TimeSpan.Zero,
            userAgentProvider: () => "RutaWaveTest/1.0");
}

public class RevokedSessionAcceptanceTests
{
    /// <summary>AC-12 (client half): a write and a read both say the session ended.</summary>
    [Fact]
    public async Task A401ThatEndsTheSessionIsReportedAsSessionEnded()
    {
        InnerTubeClient client = ReportingSession.SignedIn().CreateClient(HttpStatusCode.Unauthorized);

        InnerTubeException writeEx = await Assert.ThrowsAsync<InnerTubeException>(() =>
            client.MutateAsync("like/like", cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(InnerTubeErrorKind.SessionEnded, writeEx.Kind);
        Assert.Equal(RemoteFailure.SessionEnded, writeEx.RemoteFailure);

        InnerTubeException readEx = await Assert.ThrowsAsync<InnerTubeException>(() =>
            client.FetchAsync("browse", cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(InnerTubeErrorKind.SessionEnded, readEx.Kind);
    }

    /// <summary>AC-15 (client half): a session that could not be ended leaves Unauthorized.</summary>
    [Fact]
    public async Task A401ThatCannotEndTheSessionStaysUnauthorized()
    {
        ReportingSession session = ReportingSession.SignedIn(endsSession: false);
        InnerTubeException ex = await Assert.ThrowsAsync<InnerTubeException>(() =>
            session.CreateClient(HttpStatusCode.Unauthorized)
                .MutateAsync("like/like", cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal(InnerTubeErrorKind.Unauthorized, ex.Kind);
        Assert.Equal([["old"]], session.Reported);
    }

    /// <summary>AC-6 (client half): 429 is told apart from other failures.</summary>
    [Fact]
    public async Task A429IsClassifiedAsRateLimited()
    {
        InnerTubeClient client = ReportingSession.SignedIn().CreateClient(HttpStatusCode.TooManyRequests);
        InnerTubeException ex = await Assert.ThrowsAsync<InnerTubeException>(() =>
            client.MutateAsync("like/like", cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(RemoteFailure.RateLimited, ex.RemoteFailure);
    }

    /// <summary>AC-13: the session is told which cookies were rejected, not the ones it holds by now.</summary>
    [Fact]
    public async Task A401ReportsTheCookiesThatWereSentEvenIfTheyWereReplacedMeanwhile()
    {
        ReportingSession session = ReportingSession.SignedIn();
        InnerTubeClient client = session.CreateClient(HttpStatusCode.Unauthorized, () => session.ReplaceWith("new"));

        await Assert.ThrowsAsync<InnerTubeException>(() =>
            client.MutateAsync("like/like", cancellationToken: TestContext.Current.CancellationToken));
        session.ReplaceWith("old");
        await Assert.ThrowsAsync<InnerTubeException>(() =>
            client.FetchAsync("browse", cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal([["old"], ["old"]], session.Reported);
    }

    /// <summary>AC-16: a guest 401 reports nothing.</summary>
    [Fact]
    public async Task OnlyASignedRequestCanEndTheSession()
    {
        ReportingSession guest = new(current: null);
        await Assert.ThrowsAsync<InnerTubeException>(() =>
            guest.CreateClient(HttpStatusCode.Unauthorized)
                .FetchAsync("browse", cancellationToken: TestContext.Current.CancellationToken));
        Assert.Empty(guest.Reported);

        ReportingSession signedIn = ReportingSession.SignedIn();
        await Assert.ThrowsAsync<InnerTubeException>(() =>
            signedIn.CreateClient(HttpStatusCode.Unauthorized)
                .FetchAsync("browse", cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal([["old"]], signedIn.Reported);
    }
}
