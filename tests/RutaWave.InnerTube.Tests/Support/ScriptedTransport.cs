using System.Net;
using System.Text;
using RutaWave.Music.SharedKernel;

namespace RutaWave.InnerTube.Tests.Support;

internal sealed record CapturedRequest(
    HttpMethod Method,
    Uri? Uri,
    Dictionary<string, string[]> Headers,
    byte[]? Body)
{
    public string? GetHeader(string name)
    {
        foreach (KeyValuePair<string, string[]> kvp in Headers)
        {
            if (string.Equals(kvp.Key, name, StringComparison.OrdinalIgnoreCase))
            {
                return string.Join(", ", kvp.Value);
            }
        }

        return null;
    }

    public static async Task<CapturedRequest> CaptureAsync(HttpRequestMessage request)
    {
        Dictionary<string, string[]> headers = new(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, IEnumerable<string>> kvp in request.Headers)
        {
            headers[kvp.Key] = kvp.Value.ToArray();
        }

        byte[]? body = request.Content is not null
            ? await request.Content.ReadAsByteArrayAsync()
            : null;

        return new CapturedRequest(request.Method, request.RequestUri, headers, body);
    }
}

internal abstract record Step
{
    private Step()
    {
    }

    public static Step Status(int statusCode, string body) =>
        new StatusStep((HttpStatusCode)statusCode, Encoding.UTF8.GetBytes(body));

    public static Step Fixture(string name) =>
        new StatusStep(HttpStatusCode.OK, Support.Fixture.Data(name));

    public static Step Fail(Exception exception) => new FailStep(exception);

    internal sealed record StatusStep(HttpStatusCode StatusCode, byte[] Body) : Step;

    internal sealed record FailStep(Exception Exception) : Step;
}

internal sealed class Script
{
    public const string TestUserAgent = "RutaWaveTest/1.0";

    private readonly Lock _lock = new();
    private readonly List<Step> _steps;
    private readonly List<CapturedRequest> _requests = [];

    public Script(IEnumerable<Step> steps) => _steps = [.. steps];

    public IReadOnlyList<CapturedRequest> Requests
    {
        get
        {
            lock (_lock)
            {
                return [.. _requests];
            }
        }
    }

    public InnerTubeClient CreateClient(
        Credentials? credentials = null,
        TimeSpan? retryDelay = null,
        GuestVisitor? guestVisitor = null,
        ClientVersion? clientVersion = null,
        IInnerTubeLocaleProvider? localeProvider = null) =>
        CreateClient(
            new StubSession(credentials),
            retryDelay,
            guestVisitor,
            clientVersion,
            localeProvider);

    public InnerTubeClient CreateClient(
        ISessionProvider session,
        TimeSpan? retryDelay = null,
        GuestVisitor? guestVisitor = null,
        ClientVersion? clientVersion = null,
        IInnerTubeLocaleProvider? localeProvider = null) =>
        new(
            session: session,
            transport: async (request, cancellationToken) =>
            {
                CapturedRequest captured = await CapturedRequest.CaptureAsync(request);
                Step step;
                lock (_lock)
                {
                    _requests.Add(captured);
                    step = _steps.Count > 1 ? PopFirst() : _steps[0];
                }

                cancellationToken.ThrowIfCancellationRequested();

                return step switch
                {
                    Step.StatusStep status => (status.StatusCode, status.Body),
                    Step.FailStep fail => throw fail.Exception,
                    _ => throw new InvalidOperationException(),
                };
            },
            retryDelay: retryDelay ?? TimeSpan.Zero,
            clientVersion: clientVersion ?? new ClientVersion(new InMemoryClientVersionStore()),
            guestVisitor: guestVisitor ?? new GuestVisitor(),
            localeProvider: localeProvider ?? new FixedLocaleProvider(InnerTubeLocale.Default),
            userAgentProvider: () => TestUserAgent);

    private Step PopFirst()
    {
        Step first = _steps[0];
        _steps.RemoveAt(0);
        return first;
    }
}

internal sealed class StubSession : ISessionProvider
{
    private readonly Lock _lock = new();
    private Credentials? _credentials;

    public StubSession(Credentials? credentials = null) => _credentials = credentials;

    public Credentials? Credentials
    {
        get
        {
            lock (_lock)
            {
                return _credentials;
            }
        }
        set
        {
            lock (_lock)
            {
                _credentials = value;
            }
        }
    }

    public Task<Credentials?> CurrentCredentialsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(Credentials);

    public Task<bool> ExpireSessionAsync(IReadOnlyList<SessionCookie> cookies, CancellationToken cancellationToken = default) =>
        Task.FromResult(false);
}

internal sealed class FixedLocaleProvider : IInnerTubeLocaleProvider
{
    private readonly InnerTubeLocale _locale;

    public FixedLocaleProvider(InnerTubeLocale locale) => _locale = locale;

    public InnerTubeLocale GetCurrent() => _locale;
}

internal sealed class InMemoryClientVersionStore : IClientVersionStore
{
    public string? Value { get; set; }

    public string? Read() => Value;

    public void Write(string value) => Value = value;
}
