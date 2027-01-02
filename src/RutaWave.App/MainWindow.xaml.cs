using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.Windows.ApplicationModel.Resources;
using RutaWave.App.Auth;
using RutaWave.App.Components;
using RutaWave.App.Localization;
using RutaWave.App.NowPlaying;
using RutaWave.App.Platform;
using RutaWave.App.PlayerPage;
using RutaWave.App.Shell;
using RutaWave.App.Theme;
using RutaWave.App.WebView;
using RutaWave.AppSettings;
using RutaWave.Auth;
using RutaWave.InnerTube;
using RutaWave.Music.Catalog;
using RutaWave.Music.Playback;
using RutaWave.Music.SharedKernel;
using RutaWave.PlayerEngine;
using RutaWave.Presentation.Account;
using RutaWave.Presentation.Browse;
using RutaWave.Presentation.Entity;
using RutaWave.Presentation.Library;
using RutaWave.Presentation.Localization;
using RutaWave.Presentation.Navigation;
using RutaWave.Presentation.NowPlaying;
using RutaWave.Presentation.Search;
using RutaWave.Presentation.Shell;
using Windows.System;
using Windows.Win32;
using Player = RutaWave.PlayerEngine.PlayerEngine;

namespace RutaWave.App;

/// <summary>Builds the app's parts and hosts the shell, the full-window messages and the dialogs (macOS <c>RootView</c>).</summary>
[SuppressMessage("Reliability", "CA1001", Justification = "Nothing disposes a WinUI Window; the Closed event releases the fields.")]
public sealed partial class MainWindow : Window
{
    private static readonly TimeSpan ExitWait = TimeSpan.FromSeconds(2);

    private readonly JsonFileSettingsStore _settings = new(AppPaths.SettingsFilePath);
    private readonly ResourceStrings _strings;
    private readonly MainWindowPlacement _placement;
    private readonly WebView2EnvironmentProvider _webViewEnvironmentProvider;
    private readonly AuthSession _session;
    private readonly InnerTubeClient _innerTube;
    private readonly InnerTubeClient _accountClient = InnerTubeClient.Sessionless();
    private readonly Player _player;
    private readonly ToastCenter _toasts = new();
    private readonly NowPlayingViewModel _nowPlaying;
    private readonly CancellationTokenSource _closing = new();
    private readonly ShellViewModel _shell;
    private readonly ShellView _shellView;
    private readonly SemaphoreSlim _dialogGate = new(1, 1);
    private readonly InputNonClientPointerSource _nonClient;
    private SessionIdentity _identity;
    private double _rasterizationScale;
    private bool _isPlayerAvailable = true;
    private bool _isSignInDialogOpen;
    private bool _isLostChannelDialogOpen;
    private ContentDialog? _pageDialog;

    public MainWindow()
    {
        InitializeComponent();
        ResourceManager resources = new(Path.Combine(AppContext.BaseDirectory, "RutaWave.pri"));
        _strings = new ResourceStrings(resources, resources.CreateResourceContext());
        SetTexts();

        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "RutaWave.ico"));
        ExtendsContentIntoTitleBar = true;
        AppWindow.TitleBar.PreferredTheme = TitleBarTheme.Dark;
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;

        Preferences preferences = new(_settings);
        _placement = new MainWindowPlacement(AppWindow, preferences);

        WebView2EnvironmentProvider.ApplyInstalledRuntimeUserAgent();
        _webViewEnvironmentProvider = new WebView2EnvironmentProvider();
        WebView2SessionCleaner sessionCleaner = new(_webViewEnvironmentProvider, DispatcherQueue);
        _session = new AuthSession(new DpapiSessionStore(), sessionCleaner, new PreferencesChannelStore(preferences));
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
        _player.UsePodcastParticipantAsArtist = preferences.UsePodcastParticipantAsArtist;
        preferences.Changed += (_, key) =>
        {
            if (key == Preferences.Keys.UsePodcastParticipantAsArtist)
            {
                _player.UsePodcastParticipantAsArtist = preferences.UsePodcastParticipantAsArtist;
            }
        };
        _identity = _session.Identity;
        _nowPlaying = new NowPlayingViewModel(
            _player,
            _toasts,
            _strings,
            preferences,
            () => _session.State.IsSignedIn,
            _innerTube,
            _innerTube.WatchNextAsync,
            (videoId, rating) => _innerTube.RateVideoAsync(videoId, rating, _session.Channel?.PageId),
            () => _session.Channel?.PageId,
            doubleClickInterval: TimeSpan.FromMilliseconds(PInvoke.GetDoubleClickTime()));
        _ = _nowPlaying.RunAsync(_closing.Token);

        // Before the shell subscribes: the guest visitor is reset before the shell connects as the new guest.
        _session.PropertyChanged += OnSessionPropertyChanged;
        SearchLoader searchLoader = SearchLoader.Live(_innerTube, _innerTube);
        _shell = new ShellViewModel(
            _session,
            preferences,
            NavigationModel.Restored(
                preferences.NavigationState, _session.State.IsSignedIn, SidebarSections.FromPreference(preferences.StartingPage)),
            new AccountViewModel(_accountClient.AccountSwitcherAsync, _accountClient.AccountMenuAsync),
            new GuestModel(_accountClient.ConnectAsGuestAsync),
            new BrowseStore(
                BrowseLoader.Live(_innerTube),
                searchLoader,
                EntityLoader.Live(_innerTube, _innerTube),
                LibraryLoader.Live(_innerTube, _innerTube),
                _toasts,
                _strings,
                () => _session.State.IsSignedIn,
                () => _session.Channel?.PageId,
                preferences,
                _nowPlaying.Library),
            new SidebarViewModel(SidebarLoader.Live(_innerTube, _innerTube, _innerTube), () => _session.State.IsSignedIn, _toasts, _strings),
            new SearchFieldViewModel(
                searchLoader, () => _session.State.IsSignedIn, () => _session.Channel?.PageId, _toasts, _strings),
            _toasts,
            _strings);
        _shellView = new ShellView(
            _shell, _nowPlaying, TrackTabsLoader.Live(_innerTube, _innerTube), _toasts, preferences, _strings, ShowPageDialogAsync, Share);
        ShellHost.Content = _shellView;
        SetTitleBar(_shellView.TitleBarElement);

        _shell.PropertyChanged += OnShellChanged;
        _shell.Account.PropertyChanged += OnAccountChanged;
        RootGrid.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler(OnPointerPressed), handledEventsToo: true);
        RootGrid.SizeChanged += OnRootSizeChanged;
        RootGrid.Loaded += OnRootLoaded;
        Activated += OnActivated;
        _nonClient = InputNonClientPointerSource.GetForWindowId(AppWindow.Id);
        _nonClient.PointerPressed += OnNonClientPointerPressed;
        RootGrid.KeyDown += OnKeyDown;
        _shellView.Search.FocusReleased += OnFocusReleased;
        _shellView.FocusReleased += OnFocusReleased;
        Closed += OnWindowClosed;
        AppWindow.Closing += OnWindowClosing;

        UpdateCoveringPanels();
        UpdatePlayer();
#if DEBUG
        _shellView.AddDebugEntry("Player debug", OpenPlayerDebug);
        _shellView.AddDebugEntry("Theme gallery", OpenThemeGallery);
        _shellView.AddDebugEntry("Component gallery", OpenComponentGallery);
#endif
        // Last: maximising shows the window at once.
        _placement.MaximizeIfSaved();
    }

    private event Action<string>? PlayerLogged;

    private void SetTexts()
    {
        StoreUnavailableText.Text = _strings.GetString(StringKeys.CouldntAccessTheSavedSession);
        RetryStoreButton.Content = _strings.GetString(StringKeys.TryAgain);
        ContinueAsGuestButton.Content = _strings.GetString(StringKeys.ContinueWithoutSigningIn);
        PlayerErrorTitle.Text = _strings.GetString(StringKeys.CouldntStartThePlayer);
        RuntimeDownloadLink.Content = _strings.GetString(StringKeys.DownloadWebView2Runtime);
        RetryPlayerButton.Content = _strings.GetString(StringKeys.TryAgain);
    }

    private void OnRootLoaded(object sender, RoutedEventArgs e)
    {
        RootGrid.Loaded -= OnRootLoaded;
        _shell.SetWidth(RootGrid.ActualWidth);
        _rasterizationScale = RootGrid.XamlRoot.RasterizationScale;
        RootGrid.XamlRoot.Changed += OnXamlRootChanged;
        if (_isPlayerAvailable)
        {
            _ = InitialFocus.Focus(FocusState.Programmatic);
        }
        else
        {
            FocusPlayerError();
        }

        ShowWantedDialogs();
    }

    private void OnXamlRootChanged(XamlRoot sender, XamlRootChangedEventArgs args)
    {
        if (_rasterizationScale != sender.RasterizationScale)
        {
            _rasterizationScale = sender.RasterizationScale;
            _placement.UpdateMinimumSize();
        }
    }

    private void OnRootSizeChanged(object sender, SizeChangedEventArgs e) => _shell.SetWidth(e.NewSize.Width);

    /// <summary>A removal that waits for its toast to close is sent first; a silent server holds the window for two seconds at most.</summary>
    private async void OnWindowClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (!_toasts.HasPendingCommit)
        {
            return;
        }

        args.Cancel = true;
        sender.Hide();
        await _toasts.CommitBeforeExitAsync(ExitWait);
        Close();
    }

    private void OnWindowClosed(object sender, WindowEventArgs args)
    {
        Closed -= OnWindowClosed;
        Activated -= OnActivated;
        _nonClient.PointerPressed -= OnNonClientPointerPressed;
        _nowPlaying.SavePosition();
        _session.PropertyChanged -= OnSessionPropertyChanged;
        _shell.PropertyChanged -= OnShellChanged;
        _shell.Account.PropertyChanged -= OnAccountChanged;
        _placement.Close();
        _shellView.Close();
        _shell.Dispose();
        _closing.Cancel();
        _nowPlaying.Dispose();
        _player.Dispose();
        _innerTube.Dispose();
        _accountClient.Dispose();
        _settings.Dispose();
#if DEBUG
        _playerDebugWindow?.CloseWithMainWindow();
        _themeGalleryWindow?.CloseWithMainWindow();
#endif
    }

    // ---- Input ----

    // Once focus has left it, Tab must not stop on something invisible.
    private void OnInitialFocusLosing(UIElement sender, LosingFocusEventArgs args) => InitialFocus.IsTabStop = false;

    private void OnFocusReleased(object? sender, EventArgs e)
    {
        InitialFocus.IsTabStop = true;
        _ = InitialFocus.Focus(FocusState.Programmatic);
    }

    private void OnActivated(object sender, Microsoft.UI.Xaml.WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState == WindowActivationState.Deactivated)
        {
            _shell.SearchField.Close();
        }
    }

    // The empty parts of the title bar move the window and send no XAML input.
    private void OnNonClientPointerPressed(InputNonClientPointerSource sender, NonClientPointerEventArgs args) => _shell.SearchField.Close();

    private void OnPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        _shellView.Search.OnWindowPointerPressed(e.OriginalSource as DependencyObject);
        switch (e.GetCurrentPoint(RootGrid).Properties.PointerUpdateKind)
        {
            case PointerUpdateKind.XButton1Pressed when !_shellView.IsCovered:
                _shell.Navigation.Back();
                e.Handled = true;
                break;
            case PointerUpdateKind.XButton2Pressed when !_shellView.IsCovered:
                _shell.Navigation.Forward();
                e.Handled = true;
                break;
        }
    }

    private void OnPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Escape && ItemDrag.Cancel())
        {
            e.Handled = true;
        }
        else if (e.Key == VirtualKey.Space && !e.KeyStatus.WasKeyDown && !_shellView.IsCovered && !IsModifierDown() && IsNothingFocused())
        {
            _nowPlaying.TogglePlay();
            e.Handled = true;
        }
        else if (!_shellView.IsCovered && e.Key is VirtualKey.Z or VirtualKey.Y && IsDown(VirtualKey.Control) && !IsDown(VirtualKey.Menu)
            && FocusManager.GetFocusedElement(RootGrid.XamlRoot) is not TextBox)
        {
            if (e.Key == VirtualKey.Z && !IsDown(VirtualKey.Shift))
            {
                _toasts.UndoHistory.Undo();
                e.Handled = true;
            }
            else if (e.Key == VirtualKey.Z || !IsDown(VirtualKey.Shift))
            {
                _toasts.UndoHistory.Redo();
                e.Handled = true;
            }
        }
        else if (!_shellView.IsCovered && IsDown(VirtualKey.Control) && !IsDown(VirtualKey.Shift) && !IsDown(VirtualKey.Menu))
        {
            switch (e.Key)
            {
                case VirtualKey.F:
                    _shell.Navigation.RequestFind();
                    e.Handled = true;
                    break;
                case VirtualKey.N when !e.KeyStatus.WasKeyDown:
                    _shell.Navigation.RequestNewPlaylist();
                    e.Handled = true;
                    break;
                case VirtualKey.J when _nowPlaying.Song is not null:
                    _shell.Navigation.ShowCurrentTrack(_nowPlaying.SourceToReveal);
                    e.Handled = true;
                    break;
                case VirtualKey.P when !e.KeyStatus.WasKeyDown:
                    _shell.Navigation.IsPlayerPagePresented = !_shell.Navigation.IsPlayerPagePresented;
                    e.Handled = true;
                    break;
                case VirtualKey.L or VirtualKey.E:
                    _shell.Navigation.RequestSearchFocus();
                    e.Handled = true;
                    break;
                case >= VirtualKey.Number1 and <= VirtualKey.Number4:
                    _shell.Navigation.Select(SidebarSections.All.Single(section => section.ShortcutDigit() == (char)e.Key));
                    e.Handled = true;
                    break;
            }
        }
        else if (!_shellView.IsCovered && e.Key == VirtualKey.U && IsDown(VirtualKey.Control) && IsDown(VirtualKey.Shift)
            && !IsDown(VirtualKey.Menu) && !e.KeyStatus.WasKeyDown)
        {
            _shell.Navigation.TogglePlayerPage(PlayerPageTab.UpNext);
            e.Handled = true;
        }
    }

    // Comes after the lists, whose selection Esc clears first, and after the text fields.
    private void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Escape && !e.Handled && !_shellView.IsCovered && !IsModifierDown())
        {
            e.Handled = _shellView.EscapePlayerPage();
        }
    }

    private static bool IsModifierDown() =>
        IsDown(VirtualKey.Control) || IsDown(VirtualKey.Shift) || IsDown(VirtualKey.Menu);

    private static bool IsDown(VirtualKey key) => ModifierKeys.IsDown(key);

    // A focused control presses itself on Space; only a window without one, or a list (the sidebar), plays or pauses.
    private bool IsNothingFocused() =>
        FocusManager.GetFocusedElement(RootGrid.XamlRoot) is not Control focused
        || ReferenceEquals(focused, InitialFocus)
        || TrackRow.LeavesSpace(focused)
        || focused is PlayerPageView or ScrollViewer or Page or Frame or ListViewItem or ListViewBase or ProgressLine;

    // ---- Session and player ----

    private void OnSessionPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        // The account is still signed in while its web data is wiped, so a pending removal is dropped here rather than at the identity change.
        if (e.PropertyName == nameof(AuthSession.IsSigningOut) && _session.IsSigningOut && _session.State.IsSignedIn)
        {
            _toasts.Reset();
        }

        if (e.PropertyName is nameof(AuthSession.State) or nameof(AuthSession.Identity) or nameof(AuthSession.IsSigningOut))
        {
            UpdatePlayer();
        }
    }

    // Runs inside the session's notification, so a sign-out closes the player before it wipes the shared profile.
    private void UpdatePlayer()
    {
        if (_identity != _session.Identity)
        {
            _identity = _session.Identity;
            _innerTube.ResetGuestVisitor();
            _nowPlaying.ResetAccountState();
            _toasts.Reset();
        }

        if (PlayerRules.WantedIdentity(_session.State, _session.IsSigningOut, _identity) is { } wanted)
        {
            _player.Start(wanted);
            _nowPlaying.ResumeLastSession();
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
        _isPlayerAvailable = isAvailable;
        if (!isAvailable)
        {
            bool isRuntimeMissing = !WebView2EnvironmentProvider.IsRuntimeInstalled();
            PlayerErrorText.Text = _strings.GetString(isRuntimeMissing
                ? StringKeys.RutaWavePlaysMusicThroughMicrosoftEdgeWebView2RuntimeWhichIsNotInstalled
                : StringKeys.SomethingWentWrongWhileStartingThePlayer);
            RuntimeDownloadLink.Visibility = isRuntimeMissing ? Visibility.Visible : Visibility.Collapsed;
            AutomationProperties.SetHelpText(RetryPlayerButton, PlayerErrorText.Text);
        }

        UpdateCoveringPanels();
        FocusPlayerError();
    }

    private void UpdateCoveringPanels()
    {
        bool isStoreUnavailable = _session.State is AuthState.StoreUnavailable;
        PlayerErrorPanel.Visibility = _isPlayerAvailable ? Visibility.Collapsed : Visibility.Visible;
        StoreUnavailablePanel.Visibility = isStoreUnavailable && _isPlayerAvailable ? Visibility.Visible : Visibility.Collapsed;
        // Collapsed under a message, so that covered controls are out of reach of the keyboard and Narrator.
        _shellView.IsCovered = isStoreUnavailable || !_isPlayerAvailable;
    }

    // The sign-in dialog keeps its focus; closing it calls this again.
    private void FocusPlayerError()
    {
        if (!_isPlayerAvailable && !_isSignInDialogOpen && RootGrid.IsLoaded)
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

    private void OnRetryStoreClick(object sender, RoutedEventArgs e) => _session.Restore();

    private void OnContinueAsGuestClick(object sender, RoutedEventArgs e) => _session.ContinueAsGuest();

    private void LogPlayer(string message)
    {
        Debug.WriteLine($"player: {message}");
        PlayerLogged?.Invoke(message);
    }

    // ---- Dialogs ----

    private void OnShellChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ShellViewModel.IsSigningIn):
                ShowWantedDialogs();
                break;
            case nameof(ShellViewModel.IsStoreUnavailable):
                UpdateCoveringPanels();
                break;
            case nameof(ShellViewModel.ContentGeneration):
                // It asks about something of the previous identity.
                _pageDialog?.Hide();
                _pageDialog = null;
                break;
        }
    }

    private void OnAccountChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AccountViewModel.LostChannel))
        {
            ShowWantedDialogs();
        }
    }

    private void ShowWantedDialogs()
    {
        // A dialog needs the XAML root; loading the window comes back here.
        if (!RootGrid.IsLoaded)
        {
            return;
        }

        if (_shell.IsSigningIn && !_isSignInDialogOpen)
        {
            _ = ShowSignInAsync();
        }

        if (_shell.Account.LostChannel is { } name && !_isLostChannelDialogOpen)
        {
            _ = ShowLostChannelAsync(name);
        }
    }

    private async Task ShowSignInAsync()
    {
        _isSignInDialogOpen = true;
        try
        {
            await ShowDialogAsync(() => new SignInDialog(_session, _webViewEnvironmentProvider, _strings, RootGrid.XamlRoot));
            await _shell.EndSignInAsync();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Debug.WriteLine($"sign-in dialog: {ex.GetType().Name}");
            await ShowMessageAsync(_strings.GetString(StringKeys.CouldntClearTheSavedSession), message: null);
        }
        finally
        {
            _isSignInDialogOpen = false;
        }

        FocusPlayerError();
    }

    private async Task ShowLostChannelAsync(string name)
    {
        _isLostChannelDialogOpen = true;
        await ShowMessageAsync(
            _strings.GetString(StringKeys.ChannelNotAvailable),
            ((IStrings)_strings).Format(StringKeys.ValueIsNoLongerPartOfYourAccountRutaWaveNowUsesYourPersonalProfile, name));
        _isLostChannelDialogOpen = false;
        _shell.Account.LostChannel = null;
    }

    private async Task ShowMessageAsync(string title, string? message)
    {
        try
        {
            await ShowDialogAsync(() => new ContentDialog
            {
                Title = title,
                Content = message,
                CloseButtonText = _strings.GetString(StringKeys.OK),
                DefaultButton = ContentDialogButton.Close,
                XamlRoot = RootGrid.XamlRoot,
            });
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Debug.WriteLine($"message dialog: {ex.GetType().Name}");
        }
    }

    private Task<ContentDialogResult> ShowPageDialogAsync(Func<ContentDialog> make) => ShowDialogAsync(() =>
    {
        ContentDialog dialog = make();
        dialog.XamlRoot = RootGrid.XamlRoot;
        _pageDialog = dialog;
        return dialog;
    });

    private void Share(string title, Uri url) => ShareDialog.Show(WinRT.Interop.WindowNative.GetWindowHandle(this), title, url);

    // WinUI shows one dialog at a time and throws for a second one, so they wait for each other.
    private async Task<ContentDialogResult> ShowDialogAsync(Func<ContentDialog> make)
    {
        await _dialogGate.WaitAsync();
        try
        {
            ContentDialog dialog = make();
            dialog.Resources.MergedDictionaries.Add(AccentButtonText());
            return await dialog.ShowAsync();
        }
        finally
        {
            _ = _dialogGate.Release();
        }
    }

    // WinUI writes black on the accent button of a dark theme. The button of a dialog looks the colour up in the dialog
    // and ignores the one of the application. A contrast theme keeps WinUI's own colours, hence its empty dictionary.
    private static ResourceDictionary AccentButtonText()
    {
        Brush text = AppResources.Get<Brush>("TextOnAccentFillColorPrimaryBrush");
        return new ResourceDictionary
        {
            ThemeDictionaries =
            {
                ["Default"] = new ResourceDictionary
                {
                    ["AccentButtonForeground"] = text,
                    ["AccentButtonForegroundPointerOver"] = text,
                    ["AccentButtonForegroundPressed"] = text,
                },
                ["HighContrast"] = new ResourceDictionary(),
            },
        };
    }

#if DEBUG
    private PlayerDebugWindow? _playerDebugWindow;
    private ThemeGalleryWindow? _themeGalleryWindow;
    private Gallery.ComponentGalleryWindow? _componentGalleryWindow;

    public void OpenComponentGallery()
    {
        if (_componentGalleryWindow is null)
        {
            Gallery.ComponentGalleryWindow window = new(_strings);
            window.Closed += (_, _) => _componentGalleryWindow = null;
            _componentGalleryWindow = window;
        }

        _componentGalleryWindow.Activate();
    }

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

    private void OpenPlayerDebug()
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
    }
#endif
}
