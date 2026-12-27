using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using RutaWave.App.Auth;
using RutaWave.App.WebView;
using RutaWave.Auth;
using Windows.Graphics;

namespace RutaWave.App;

public sealed partial class MainWindow : Window
{
    private const int DefaultWidth = 1280;
    private const int DefaultHeight = 800;
    private const double DefaultDpi = 96;

    private readonly WebView2EnvironmentProvider _webViewEnvironmentProvider;
    private readonly AuthSession _session;
    private bool _isSignInDialogOpen;

    public MainWindow()
    {
        InitializeComponent();

        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "RutaWave.ico"));
        AppWindow.TitleBar.PreferredTheme = TitleBarTheme.Dark;

        double scale = GetDpiForWindow(Win32Interop.GetWindowFromWindowId(AppWindow.Id)) / DefaultDpi;
        AppWindow.Resize(new SizeInt32((int)(DefaultWidth * scale), (int)(DefaultHeight * scale)));

        _webViewEnvironmentProvider = new WebView2EnvironmentProvider();
        WebView2SessionCleaner sessionCleaner = new(_webViewEnvironmentProvider, DispatcherQueue);
        _session = new AuthSession(
            new DpapiSessionStore(),
            sessionCleaner,
            new InMemorySelectedChannelStore());

        _session.PropertyChanged += OnSessionPropertyChanged;
        Closed += OnWindowClosed;

        UpdateAuthUi();
    }

    private void OnWindowClosed(object sender, WindowEventArgs args)
    {
        _session.PropertyChanged -= OnSessionPropertyChanged;
        Closed -= OnWindowClosed;
    }

    private void OnSessionPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(AuthSession.State)
            or nameof(AuthSession.IsSigningOut)
            or nameof(AuthSession.SignOutError))
        {
            if (DispatcherQueue.HasThreadAccess)
            {
                UpdateAuthUi();
            }
            else
            {
                _ = DispatcherQueue.TryEnqueue(UpdateAuthUi);
            }
        }
    }

    private void UpdateAuthUi()
    {
        bool storeUnavailable = _session.State is AuthState.StoreUnavailable;
        StoreUnavailablePanel.Visibility = storeUnavailable ? Visibility.Visible : Visibility.Collapsed;
        AuthDebugPanel.Visibility = storeUnavailable ? Visibility.Collapsed : Visibility.Visible;

        bool isSignedIn = _session.State.IsSignedIn;
        AuthStateText.Text = _session.State switch
        {
            AuthState.SignedIn => "Signed in",
            AuthState.StoreUnavailable => "Store unavailable",
            _ => "Signed out",
        };

        SignInButton.IsEnabled = !isSignedIn && !_session.IsSigningOut && !_isSignInDialogOpen;
        SignOutButton.IsEnabled = isSignedIn && !_session.IsSigningOut;

        if (_session.SignOutError is not null)
        {
            AuthErrorText.Text = "Couldn't sign out";
            AuthErrorText.Visibility = Visibility.Visible;
        }
        else
        {
            AuthErrorText.Visibility = Visibility.Collapsed;
        }
    }

    private async void OnSignInClick(object sender, RoutedEventArgs e)
    {
        if (_isSignInDialogOpen || RootGrid.XamlRoot is null)
        {
            return;
        }

        _isSignInDialogOpen = true;
        UpdateAuthUi();

        try
        {
            SignInDialog dialog = new(_session, _webViewEnvironmentProvider, RootGrid.XamlRoot);
            _ = await dialog.ShowAsync();
            if (!dialog.DidComplete)
            {
                await _session.CancelSignInAsync();
            }
        }
        finally
        {
            _isSignInDialogOpen = false;
            UpdateAuthUi();
        }
    }

    private async void OnSignOutClick(object sender, RoutedEventArgs e)
    {
        await _session.SignOutAsync();
    }

    private void OnRetryStoreClick(object sender, RoutedEventArgs e)
    {
        _session.Restore();
    }

    private void OnContinueAsGuestClick(object sender, RoutedEventArgs e)
    {
        _session.ContinueAsGuest();
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(nint hwnd);
}
