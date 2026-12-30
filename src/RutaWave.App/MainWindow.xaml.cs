using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.ApplicationModel.Resources;
using RutaWave.App.Auth;
using RutaWave.App.Localization;
using RutaWave.App.Platform;
using RutaWave.App.WebView;
using RutaWave.Auth;
using RutaWave.InnerTube;
using RutaWave.Music.Catalog;
using RutaWave.Music.Playback;
using RutaWave.PlayerEngine;
using RutaWave.Presentation.Localization;
using Windows.Graphics;
using Player = RutaWave.PlayerEngine.PlayerEngine;

namespace RutaWave.App;

[SuppressMessage("Reliability", "CA1001", Justification = "Nothing disposes a WinUI Window; the Closed event releases the fields.")]
public sealed partial class MainWindow : Window
{
    private const int DefaultWidth = 1280;
    private const int DefaultHeight = 800;
    private const double DefaultDpi = 96;

    private readonly WebView2EnvironmentProvider _webViewEnvironmentProvider;
    private readonly AuthSession _session;
    private readonly InnerTubeClient _innerTube;
    private readonly Player _player;
    private SessionIdentity _identity;
    private bool _isSignInDialogOpen;
    private string? _sessionCleanupError;

    public MainWindow()
    {
        InitializeComponent();
        ResourceManager resources = new(Path.Combine(AppContext.BaseDirectory, "RutaWave.pri"));
        ResourceStrings strings = new(resources, resources.CreateResourceContext());
        SignInButton.Content = strings.GetString(StringKeys.SignIn);
        SignOutButton.Content = strings.GetString(StringKeys.SignOut);

        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "RutaWave.ico"));
        AppWindow.TitleBar.PreferredTheme = TitleBarTheme.Dark;

        double defaultWidth = Application.Current.Resources["DefaultWindowWidth"] is double w ? w : DefaultWidth;
        double defaultHeight = Application.Current.Resources["DefaultWindowHeight"] is double h ? h : DefaultHeight;
        double scale = GetDpiForWindow(Win32Interop.GetWindowFromWindowId(AppWindow.Id)) / DefaultDpi;
        AppWindow.Resize(new SizeInt32((int)(defaultWidth * scale), (int)(defaultHeight * scale)));

        WebView2EnvironmentProvider.ApplyInstalledRuntimeUserAgent();
        _webViewEnvironmentProvider = new WebView2EnvironmentProvider();
        WebView2SessionCleaner sessionCleaner = new(_webViewEnvironmentProvider, DispatcherQueue);
        _session = new AuthSession(
            new DpapiSessionStore(),
            sessionCleaner,
            new InMemorySelectedChannelStore());

        _innerTube = new InnerTubeClient(_session);
        _player = new Player(
            new WebView2PlayerHostFactory(_webViewEnvironmentProvider, _session, ShowPlayerAvailability, LogPlayer),
            log: LogPlayer)
        {
            Rate = (videoId, status) => _innerTube.RateVideoAsync(videoId, status switch
            {
                LikeStatus.Like => Rating.Like,
                LikeStatus.Dislike => Rating.Dislike,
                _ => Rating.Indifferent,
            }),
        };
        _identity = _session.Identity;

        _session.PropertyChanged += OnSessionPropertyChanged;
        Closed += OnWindowClosed;

        UpdateAuthUi();
        UpdatePlayer();
#if DEBUG
        AddPlayerDebugButton();
        AddThemeGalleryButton();
#endif
    }

    private event Action<string>? PlayerLogged;

    private void OnWindowClosed(object sender, WindowEventArgs args)
    {
        _session.PropertyChanged -= OnSessionPropertyChanged;
        Closed -= OnWindowClosed;
        _player.Dispose();
        _innerTube.Dispose();
#if DEBUG
        _playerDebugWindow?.CloseWithMainWindow();
        _themeGalleryWindow?.CloseWithMainWindow();
#endif
    }

    private void OnSessionPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(AuthSession.State)
            or nameof(AuthSession.Identity)
            or nameof(AuthSession.IsSigningOut)
            or nameof(AuthSession.SignOutError))
        {
            if (DispatcherQueue.HasThreadAccess)
            {
                OnSessionChanged();
            }
            else
            {
                _ = DispatcherQueue.TryEnqueue(OnSessionChanged);
            }
        }
    }

    private void OnSessionChanged()
    {
        UpdatePlayer();
        UpdateAuthUi();
    }

    // Runs inside the session's notification, so a sign-out closes the player before it wipes the shared profile.
    private void UpdatePlayer()
    {
        if (_identity != _session.Identity)
        {
            _identity = _session.Identity;
            _innerTube.ResetGuestVisitor();
        }

        if (PlayerRules.WantedIdentity(_session.State, _session.IsSigningOut, _identity) is { } wanted)
        {
            _player.Start(wanted);
        }
        else
        {
            // The message would otherwise cover the store-unavailable actions.
            ShowPlayerAvailability(true);
            _player.Stop();
        }
    }

    private void ShowPlayerAvailability(bool isAvailable)
    {
        PlayerErrorPanel.Visibility = isAvailable ? Visibility.Collapsed : Visibility.Visible;
        // Collapsed, so that covered controls are out of reach of the keyboard and Narrator.
        SessionContent.Visibility = isAvailable ? Visibility.Visible : Visibility.Collapsed;
        if (isAvailable)
        {
            return;
        }

        bool isRuntimeMissing = !WebView2EnvironmentProvider.IsRuntimeInstalled();
        PlayerErrorText.Text = isRuntimeMissing
            ? "RutaWave plays music through Microsoft Edge WebView2 Runtime, which is not installed."
            : "Something went wrong while starting the player.";
        RuntimeDownloadLink.Visibility = isRuntimeMissing ? Visibility.Visible : Visibility.Collapsed;
        AutomationProperties.SetHelpText(RetryPlayerButton, PlayerErrorText.Text);
        FocusPlayerError();
    }

    // The sign-in dialog keeps its focus; OnSignInClick calls this again once it closes.
    private void FocusPlayerError()
    {
        if (PlayerErrorPanel.Visibility == Visibility.Visible && !_isSignInDialogOpen)
        {
            PlayerErrorPanel.UpdateLayout();
            _ = RetryPlayerButton.Focus(FocusState.Programmatic);
        }
    }

    private void OnRetryPlayerClick(object sender, RoutedEventArgs e)
    {
        // Hidden first: the new host can report a failure from its constructor.
        ShowPlayerAvailability(true);
        _player.Restart();
    }

    private void LogPlayer(string message)
    {
        Debug.WriteLine($"player: {message}");
        PlayerLogged?.Invoke(message);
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

        string? error = _sessionCleanupError ?? (_session.SignOutError is not null ? "Couldn't sign out" : null);
        if (error is not null)
        {
            AuthErrorText.Text = error;
            AuthErrorText.Visibility = Visibility.Visible;
            PlayerAuthErrorText.Text = error;
            PlayerAuthErrorText.Visibility = Visibility.Visible;
        }
        else
        {
            AuthErrorText.Visibility = Visibility.Collapsed;
            PlayerAuthErrorText.Visibility = Visibility.Collapsed;
        }
    }

    private async void OnSignInClick(object sender, RoutedEventArgs e)
    {
        if (_isSignInDialogOpen || RootGrid.XamlRoot is null)
        {
            return;
        }

        _isSignInDialogOpen = true;
        _sessionCleanupError = null;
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
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _sessionCleanupError = "Couldn't clear the sign-in session";
        }
        finally
        {
            _isSignInDialogOpen = false;
            UpdateAuthUi();
            FocusPlayerError();
        }
    }

    private async void OnSignOutClick(object sender, RoutedEventArgs e)
    {
        _sessionCleanupError = null;
        try
        {
            await _session.SignOutAsync();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _sessionCleanupError = "Couldn't sign out";
        }

        UpdateAuthUi();
    }

    private void OnRetryStoreClick(object sender, RoutedEventArgs e)
    {
        _session.Restore();
    }

    private void OnContinueAsGuestClick(object sender, RoutedEventArgs e)
    {
        _session.ContinueAsGuest();
    }

#if DEBUG
    private PlayerDebugWindow? _playerDebugWindow;
    private ThemeGalleryWindow? _themeGalleryWindow;

    public void OpenThemeGallery()
    {
        if (_themeGalleryWindow is null)
        {
            ThemeGalleryWindow window = new(AppWindow);
            window.Closed += (_, _) => _themeGalleryWindow = null;
            _themeGalleryWindow = window;
        }

        _themeGalleryWindow.Activate();
    }

    private void AddPlayerDebugButton()
    {
        Button button = new() { Content = "Player debug", HorizontalAlignment = HorizontalAlignment.Center };
        button.Click += (_, _) =>
        {
            if (_playerDebugWindow is null)
            {
                PlayerDebugWindow window = new(_player, AppWindow);
                PlayerLogged += window.AppendLog;
                window.Closed += (_, _) =>
                {
                    PlayerLogged -= window.AppendLog;
                    _playerDebugWindow = null;
                };
                _playerDebugWindow = window;
            }

            _playerDebugWindow.Activate();
        };
        AuthDebugPanel.Children.Add(button);
    }

    private void AddThemeGalleryButton()
    {
        Button button = new() { Content = "Theme gallery", HorizontalAlignment = HorizontalAlignment.Center };
        button.Click += (_, _) => OpenThemeGallery();
        AuthDebugPanel.Children.Add(button);
    }
#endif

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(nint hwnd);
}
