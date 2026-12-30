using Microsoft.Web.WebView2.Core;
using RutaWave.App.WebView;
using RutaWave.Auth;
using RutaWave.Music.SharedKernel;
using RutaWave.PlayerEngine;
using Windows.Foundation;

namespace RutaWave.App.Platform;

/// <summary>The hidden player page: a WebView2 controller on a message-only window (ADR 0002). UI thread only.</summary>
internal sealed class WebView2PlayerHost : IPlayerWebView
{
    private const string MusicUri = "https://music.youtube.com";

    private readonly WebView2EnvironmentProvider _environmentProvider;
    private readonly bool _isGuest;
    private readonly IReadOnlyList<SessionCookie> _cookies;
    private readonly Action<bool> _availabilityChanged;
    private readonly Action<string> _log;
    private readonly NavigationTracker _navigations = new();

    private MessageOnlyWindow? _window;
    private CoreWebView2Controller? _controller;
    private CoreWebView2? _core;
    private Uri? _queuedUrl;
    private bool _disposed;

    public WebView2PlayerHost(
        WebView2EnvironmentProvider environmentProvider,
        bool isGuest,
        IReadOnlyList<SessionCookie> cookies,
        Action<bool> availabilityChanged,
        Action<string> log)
    {
        _environmentProvider = environmentProvider;
        _isGuest = isGuest;
        _cookies = cookies;
        _availabilityChanged = availabilityChanged;
        _log = log;
        _ = InitializeAsync(retries: 0);
    }

    public event EventHandler<WebViewMessageEventArgs>? MessageReceived;
    public event EventHandler<object?>? NavigationCommitted;
    public event EventHandler<WebViewNavigationFailedEventArgs>? NavigationFailed;
    public event EventHandler? ProcessCrashed;

    public Uri? Url
    {
        get
        {
            try
            {
                return Uri.TryCreate(_core?.Source, UriKind.Absolute, out Uri? url) ? url : null;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // The browser process is gone and its ProcessFailed event has not arrived yet.
                return null;
            }
        }
    }

    public object? Navigate(Uri url)
    {
        object token = _navigations.Request(url);
        if (_core is { } core)
        {
            NavigateCore(core, url);
        }
        else
        {
            _queuedUrl = url;
        }

        return token;
    }

    public void StopLoading()
    {
        _queuedUrl = null;
        try
        {
            _core?.Stop();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _log($"stop failed: {ex.GetType().Name}");
        }
    }

    public async Task<bool> RunAsync(string action, string argsJson, CancellationToken cancellationToken = default)
    {
        if (_core is not { } core)
        {
            return false;
        }

        // ExecuteScriptAsync does not await the promise that __bridge.run returns.
        string response = await core
            .CallDevToolsProtocolMethodAsync("Runtime.evaluate", BridgeEvaluation.Request(action, argsJson))
            .AsTask(cancellationToken);
        return BridgeEvaluation.IsAccepted(response);
    }

    public void Dispose()
    {
        _disposed = true;
        CloseController();
    }

    private async Task InitializeAsync(int retries)
    {
        bool started = await Retry.UntilSuccessAsync(TryInitializeAsync, retries, PlayerRules.FailedLoadRetryDelay);
        if (!started && !_disposed)
        {
            _availabilityChanged(false);
        }
    }

    // True also once disposed: there is nothing left to do, so the retries stop.
    private async Task<bool> TryInitializeAsync()
    {
        try
        {
            if (_disposed)
            {
                return true;
            }

            CoreWebView2Environment environment = await _environmentProvider.GetEnvironmentAsync();
            if (_disposed)
            {
                return true;
            }

            _window = new MessageOnlyWindow("RutaWavePlayer");
            CoreWebView2ControllerOptions options = environment.CreateCoreWebView2ControllerOptions();
            options.IsInPrivateModeEnabled = _isGuest;
            CoreWebView2Controller controller = await environment.CreateCoreWebView2ControllerAsync(_window.Reference, options);
            if (_disposed)
            {
                controller.Close();
                return true;
            }

            _controller = controller;
            controller.Bounds = new Rect(0, 0, 1, 1);
            CoreWebView2 core = controller.CoreWebView2;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            // Nobody can answer a dialog of a hidden page, and an open one blocks it.
            core.Settings.AreDefaultScriptDialogsEnabled = false;
            await core.AddScriptToExecuteOnDocumentCreatedAsync(PlayerScripts.DocumentCreated);
            if (!_isGuest && !_disposed)
            {
                // Before the cookies: a browser that died during the reset then still fails the attempt.
                await ResetPermissionsAsync(core);
                if (!_disposed)
                {
                    await SeedCookiesAsync(core.CookieManager);
                }
            }

            if (_disposed)
            {
                return true;
            }

            core.NavigationStarting += OnNavigationStarting;
            core.ContentLoading += OnContentLoading;
            core.NavigationCompleted += OnNavigationCompleted;
            core.ScriptDialogOpening += OnScriptDialogOpening;
            core.NewWindowRequested += OnNewWindowRequested;
            core.WebMessageReceived += OnWebMessageReceived;
            core.ProcessFailed += OnProcessFailed;
            core.DownloadStarting += OnDownloadStarting;
            core.PermissionRequested += OnPermissionRequested;
            _core = core;
            _availabilityChanged(true);
            if (_queuedUrl is { } url)
            {
                _queuedUrl = null;
                NavigateCore(core, url);
            }

            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            CloseController();
            if (_disposed)
            {
                return true;
            }

            _log($"player host failed: {ex.GetType().Name} 0x{ex.HResult:X8}");
            _environmentProvider.Reset();
            return false;
        }
    }

    // A grant saved in the shared profile would be used without asking PermissionRequested.
    private async Task ResetPermissionsAsync(CoreWebView2 core)
    {
        CoreWebView2Profile profile;
        IReadOnlyList<CoreWebView2PermissionSetting> settings;
        try
        {
            profile = core.Profile;
            settings = await profile.GetNonDefaultPermissionSettingsAsync();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _log($"permission list failed: {ex.GetType().Name} 0x{ex.HResult:X8}");
            return;
        }

        foreach (CoreWebView2PermissionSetting setting in settings)
        {
            if (_disposed)
            {
                return;
            }

            try
            {
                if (setting.PermissionState is CoreWebView2PermissionState.Allow
                    && setting.PermissionKind is not CoreWebView2PermissionKind.Autoplay)
                {
                    await profile.SetPermissionStateAsync(
                        setting.PermissionKind,
                        setting.PermissionOrigin,
                        CoreWebView2PermissionState.Default);
                }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                _log($"permission reset failed: {ex.GetType().Name} 0x{ex.HResult:X8}");
            }
        }
    }

    // Cookies the profile already holds are newer than the stored copies, so restore only into an empty profile.
    private async Task SeedCookiesAsync(CoreWebView2CookieManager manager)
    {
        IReadOnlyList<CoreWebView2Cookie> existing = await manager.GetCookiesAsync(MusicUri);
        if (_disposed || existing.Any(cookie => cookie.Name == "SAPISID"))
        {
            return;
        }

        // SAPISID last: it marks a finished restore, so an interrupted one is redone in full.
        foreach (SessionCookie cookie in _cookies.OrderBy(cookie => cookie.Name == "SAPISID"))
        {
            CoreWebView2Cookie seeded = manager.CreateCookie(cookie.Name, cookie.Value, cookie.Domain, cookie.Path);
            seeded.IsSecure = cookie.IsSecure;
            seeded.IsHttpOnly = cookie.IsHttpOnly;
            if (cookie.Expires is { } expires)
            {
                seeded.Expires = expires.ToUnixTimeSeconds();
            }

            manager.AddOrUpdateCookie(seeded);
        }
    }

    private void NavigateCore(CoreWebView2 core, Uri url)
    {
        try
        {
            core.Navigate(url.AbsoluteUri);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // The browser process is gone: its ProcessFailed event makes the engine navigate again.
            _log($"navigate failed: {ex.GetType().Name}");
        }
    }

    private void OnNavigationStarting(CoreWebView2 sender, CoreWebView2NavigationStartingEventArgs args)
    {
        Uri? url = Uri.TryCreate(args.Uri, UriKind.Absolute, out Uri? parsed) ? parsed : null;
        args.Cancel = !PlayerRules.IsAllowedMainFrameNavigation(url);
        if (!_navigations.Started(args.NavigationId, url) && !args.IsRedirected)
        {
            _log("navigation not started by the app");
        }
    }

    // Before any script of the new document runs, so the engine resets its state ahead of the page's "ready".
    private void OnContentLoading(CoreWebView2 sender, CoreWebView2ContentLoadingEventArgs args)
    {
        if (!args.IsErrorPage)
        {
            NavigationCommitted?.Invoke(this, _navigations.TokenOf(args.NavigationId));
        }
    }

    private void OnNavigationCompleted(CoreWebView2 sender, CoreWebView2NavigationCompletedEventArgs args)
    {
        object? token = _navigations.TokenOf(args.NavigationId);
        if (!_navigations.Finished(args.NavigationId) || args.IsSuccess)
        {
            return;
        }

        bool isCancelled = args.WebErrorStatus is CoreWebView2WebErrorStatus.OperationCanceled
            or CoreWebView2WebErrorStatus.ConnectionAborted;
        _log($"navigation error {args.WebErrorStatus} http={args.HttpStatusCode}");
        // As on macOS, an HTTP error page is not a load failure: the engine's watchdog reloads it.
        if (args.HttpStatusCode >= 400)
        {
            return;
        }

        NavigationFailed?.Invoke(this, new WebViewNavigationFailedEventArgs(isCancelled, navigation: token));
    }

    private void OnScriptDialogOpening(CoreWebView2 sender, CoreWebView2ScriptDialogOpeningEventArgs args)
    {
        // Accepting lets a navigation past "beforeunload"; every other dialog is dismissed.
        if (args.Kind is CoreWebView2ScriptDialogKind.Beforeunload)
        {
            args.Accept();
        }
    }

    private void OnNewWindowRequested(CoreWebView2 sender, CoreWebView2NewWindowRequestedEventArgs args) => args.Handled = true;

    private void OnDownloadStarting(CoreWebView2 sender, CoreWebView2DownloadStartingEventArgs args)
    {
        args.Cancel = true;
        args.Handled = true;
    }

    private void OnPermissionRequested(CoreWebView2 sender, CoreWebView2PermissionRequestedEventArgs args)
    {
        if (args.PermissionKind is not CoreWebView2PermissionKind.Autoplay)
        {
            // The profile is shared with the sign-in dialog, so the refusal must not be remembered there.
            args.SavesInProfile = false;
            args.State = CoreWebView2PermissionState.Deny;
        }
    }

    private void OnWebMessageReceived(CoreWebView2 sender, CoreWebView2WebMessageReceivedEventArgs args)
    {
        string body;
        try
        {
            body = args.TryGetWebMessageAsString();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Not a string, so not from bridge.js.
            return;
        }

        if (Uri.TryCreate(args.Source, UriKind.Absolute, out Uri? source))
        {
            MessageReceived?.Invoke(this, new WebViewMessageEventArgs(body, isMainFrame: true, source.Scheme, source.Host, source.Port));
        }
    }

    private void OnProcessFailed(CoreWebView2 sender, CoreWebView2ProcessFailedEventArgs args)
    {
        _log($"process failed: {args.ProcessFailedKind} {args.Reason} exit={args.ExitCode}");
        switch (args.ProcessFailedKind)
        {
            case CoreWebView2ProcessFailedKind.RenderProcessExited:
                ProcessCrashed?.Invoke(this, EventArgs.Empty);
                break;
            case CoreWebView2ProcessFailedKind.BrowserProcessExited:
                CloseController();
                _environmentProvider.Reset();
                ProcessCrashed?.Invoke(this, EventArgs.Empty);
                _ = InitializeAsync(PlayerRules.MaxReloadAttempts);
                break;
        }
    }

    private void CloseController()
    {
        _core = null;
        try
        {
            _controller?.Close();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _log($"close failed: {ex.GetType().Name}");
        }

        _controller = null;
        _window?.Dispose();
        _window = null;
    }
}

internal sealed class WebView2PlayerHostFactory(
    WebView2EnvironmentProvider environmentProvider,
    AuthSession session,
    Action<bool> availabilityChanged,
    Action<string> log) : IPlayerWebViewFactory
{
    public IPlayerWebView Create(SessionIdentity identity) =>
        new WebView2PlayerHost(
            environmentProvider,
            !identity.IsSignedIn,
            session.State is AuthState.SignedIn signedIn ? signedIn.Cookies : (IReadOnlyList<SessionCookie>)[],
            availabilityChanged,
            log);
}
