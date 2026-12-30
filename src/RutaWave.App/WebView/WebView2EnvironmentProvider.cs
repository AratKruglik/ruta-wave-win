using Microsoft.Web.WebView2.Core;
using RutaWave.App.Auth;
using RutaWave.Auth;

namespace RutaWave.App.WebView;

/// <summary>
/// Owns the single shared <see cref="CoreWebView2Environment"/> for the app (ADR 0002, ADR 0004).
/// Both the sign-in dialog and the player reuse this environment so they share the
/// default profile under <c>%LOCALAPPDATA%\RutaWave\WebView2</c>.
/// </summary>
public sealed class WebView2EnvironmentProvider
{
    private Task<CoreWebView2Environment>? _environmentTask;

    /// <summary>
    /// Optional live default-profile instance (e.g. while the sign-in dialog is open),
    /// allowing browsing data to be cleared without spinning up a temporary controller.
    /// </summary>
    internal Func<CoreWebView2Profile?>? ActiveProfileProvider { get; set; }

    /// <summary>
    /// Returns the shared environment, creating it on first use. Must be called on the UI thread.
    /// Updates <see cref="SignInRules.UserAgent"/> from the runtime's reported version.
    /// </summary>
    public Task<CoreWebView2Environment> GetEnvironmentAsync()
    {
        if (_environmentTask is null || _environmentTask.IsFaulted || _environmentTask.IsCanceled)
        {
            _environmentTask = CreateEnvironmentAsync();
        }

        return _environmentTask;
    }

    /// <summary>Drops the environment after its browser process died or a controller could not be created.</summary>
    public void Reset() => _environmentTask = null;

    public static bool IsRuntimeInstalled() => InstalledRuntimeVersion() is not null;

    public static void ApplyInstalledRuntimeUserAgent()
    {
        if (InstalledRuntimeVersion() is { } version)
        {
            SignInRules.UserAgent = SignInRules.FormatUserAgent(ExtractVersionToken(version));
        }
    }

    private static string? InstalledRuntimeVersion()
    {
        try
        {
            string version = CoreWebView2Environment.GetAvailableBrowserVersionString();
            return string.IsNullOrWhiteSpace(version) ? null : version;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return null;
        }
    }

    private static async Task<CoreWebView2Environment> CreateEnvironmentAsync()
    {
        Directory.CreateDirectory(AppPaths.WebView2UserDataFolder);

        CoreWebView2Environment environment = await CoreWebView2Environment.CreateWithOptionsAsync(
            browserExecutableFolder: null,
            userDataFolder: AppPaths.WebView2UserDataFolder,
            options: new CoreWebView2EnvironmentOptions { AdditionalBrowserArguments = "--autoplay-policy=no-user-gesture-required" });

        string version = ExtractVersionToken(environment.BrowserVersionString);
        SignInRules.UserAgent = SignInRules.FormatUserAgent(version);

        return environment;
    }

    private static string ExtractVersionToken(string browserVersionString)
    {
        if (string.IsNullOrWhiteSpace(browserVersionString))
        {
            return SignInRules.DefaultWebView2Version;
        }

        string trimmed = browserVersionString.Trim();
        int spaceIndex = trimmed.IndexOf(' ', StringComparison.Ordinal);
        return spaceIndex > 0 ? trimmed[..spaceIndex] : trimmed;
    }
}
