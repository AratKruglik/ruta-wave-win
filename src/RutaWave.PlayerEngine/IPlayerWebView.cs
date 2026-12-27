using RutaWave.Auth;

namespace RutaWave.PlayerEngine;

/// <summary>
/// A message received from the page's <c>bridge.js</c>.
/// WebView2 note (row 3.3): pass <c>CoreWebView2WebMessageReceivedEventArgs.TryGetWebMessageAsString()</c>
/// as <see cref="Body"/> so the 256 KiB UTF-8 cap in <see cref="BridgeMessage"/> stays identical to macOS.
/// </summary>
public sealed class WebViewMessageEventArgs(
    string body,
    bool isMainFrame,
    string scheme,
    string host,
    int port) : EventArgs
{
    public string Body { get; } = body;
    public bool IsMainFrame { get; } = isMainFrame;
    public string Scheme { get; } = scheme;
    public string Host { get; } = host;
    public int Port { get; } = port;
}

public sealed class WebViewNavigationFailedEventArgs(
    bool isCancelled,
    string? errorDomain = null,
    int errorCode = 0,
    string? message = null,
    object? navigation = null) : EventArgs
{
    public bool IsCancelled { get; } = isCancelled;
    public string? ErrorDomain { get; } = errorDomain;
    public int ErrorCode { get; } = errorCode;
    public string? Message { get; } = message;
    public object? Navigation { get; } = navigation;
}

/// <summary>
/// Abstraction over the hidden browser host (WebView2 on Windows, fakes in tests).
/// </summary>
public interface IPlayerWebView : IDisposable
{
    Uri? Url { get; }

    /// <summary>Begins a navigation and returns an optional navigation token passed back to committed/failed events.</summary>
    object? Navigate(Uri url);

    void StopLoading();

    /// <summary>
    /// Runs <c>window.__bridge.run(action, args)</c> in the page and returns whether the page accepted the call.
    /// <paramref name="argsJson"/> is a JSON array literal (e.g. <c>"[30]"</c>).
    /// </summary>
    Task<bool> RunAsync(string action, string argsJson, CancellationToken cancellationToken = default);

    event EventHandler<WebViewMessageEventArgs>? MessageReceived;
    event EventHandler<object?>? NavigationCommitted;
    event EventHandler<WebViewNavigationFailedEventArgs>? NavigationFailed;
    event EventHandler? ProcessCrashed;
}

/// <summary>
/// Creates a fresh <see cref="IPlayerWebView"/> for the requested session identity (guest, personal, or channel).
/// </summary>
public interface IPlayerWebViewFactory
{
    IPlayerWebView Create(SessionIdentity identity);
}
