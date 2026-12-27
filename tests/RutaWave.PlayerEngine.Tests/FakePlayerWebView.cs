using RutaWave.Auth;

namespace RutaWave.PlayerEngine.Tests;

internal sealed class FakePlayerWebView : IPlayerWebView
{
    public SessionIdentity Identity { get; }
    public Uri? Url { get; set; }
    public List<Uri> Navigations { get; } = [];
    public List<(string Action, string ArgsJson)> Calls { get; } = [];
    public bool StopLoadingCalled { get; private set; }
    public bool Disposed { get; private set; }
    public bool NextRunResult { get; set; } = true;

    public event EventHandler<WebViewMessageEventArgs>? MessageReceived;
    public event EventHandler<object?>? NavigationCommitted;
    public event EventHandler<WebViewNavigationFailedEventArgs>? NavigationFailed;
    public event EventHandler? ProcessCrashed;

    public FakePlayerWebView(SessionIdentity identity)
    {
        Identity = identity;
    }

    public object? Navigate(Uri url)
    {
        Url = url;
        Navigations.Add(url);
        return new object();
    }

    public void StopLoading() => StopLoadingCalled = true;

    public Task<bool> RunAsync(string action, string argsJson, CancellationToken cancellationToken = default)
    {
        Calls.Add((action, argsJson));
        return Task.FromResult(NextRunResult);
    }

    public void RaiseMessage(string body, bool isMainFrame = true, string scheme = "https", string host = "music.youtube.com", int port = 443) =>
        MessageReceived?.Invoke(this, new WebViewMessageEventArgs(body, isMainFrame, scheme, host, port));

    public void RaiseCommitted(object? navigation = null) =>
        NavigationCommitted?.Invoke(this, navigation);

    public void RaiseFailed(WebViewNavigationFailedEventArgs args) =>
        NavigationFailed?.Invoke(this, args);

    public void RaiseCrashed() =>
        ProcessCrashed?.Invoke(this, EventArgs.Empty);

    public void Dispose() => Disposed = true;
}

internal sealed class FakePlayerWebViewFactory : IPlayerWebViewFactory
{
    public List<FakePlayerWebView> Created { get; } = [];

    public FakePlayerWebView Last => Created[^1];

    public IPlayerWebView Create(SessionIdentity identity)
    {
        FakePlayerWebView view = new(identity);
        Created.Add(view);
        return view;
    }
}

internal sealed class ManualTimeProvider : TimeProvider
{
    private DateTimeOffset _utcNow = new(2026, 12, 27, 12, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _utcNow;

    public override long GetTimestamp() => _utcNow.UtcTicks;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public void Advance(TimeSpan delta) => _utcNow = _utcNow.Add(delta);
}
