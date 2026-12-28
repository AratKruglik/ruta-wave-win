using System.Reflection;

namespace RutaWave.PlayerEngine;

/// <summary>
/// Embedded JavaScript scripts injected into the hidden player WebView2 document.
/// </summary>
public static class PlayerScripts
{
    public const string BridgeResourceName = "RutaWave.PlayerEngine.Resources.bridge.js";
    public const string IdleNeutraliserResourceName = "RutaWave.PlayerEngine.Resources.idle-neutraliser.js";

    private static readonly Lazy<string> LazyBridge = new(() => LoadResource(BridgeResourceName));
    private static readonly Lazy<string> LazyIdleNeutraliser = new(() => LoadResource(IdleNeutraliserResourceName));

    /// <summary>
    /// Document-end bridge script. Posts JSON <b>strings</b> via <c>window.chrome.webview.postMessage</c>;
    /// the host reads <c>CoreWebView2WebMessageReceivedEventArgs.TryGetWebMessageAsString()</c>.
    /// </summary>
    public static string Bridge => LazyBridge.Value;

    /// <summary>
    /// Document-start script that neutralises YouTube Music's idle detection (<c>window._lact</c>).
    /// </summary>
    public static string IdleNeutraliser => LazyIdleNeutraliser.Value;

    /// <summary>
    /// Both scripts for WebView2, which injects before parsing and into every frame: only the main frame gets them,
    /// and the bridge waits for the end of the document as on macOS.
    /// </summary>
    public static string DocumentCreated =>
        $$"""
        if (window === window.top) {
        {{IdleNeutraliser}}
        document.addEventListener('DOMContentLoaded', () => {
        {{Bridge}}
        });
        }
        """;

    private static string LoadResource(string name)
    {
        Assembly assembly = typeof(PlayerScripts).Assembly;
        using Stream stream = assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Embedded script resource not found: {name}");
        using StreamReader reader = new(stream);
        return reader.ReadToEnd();
    }
}
