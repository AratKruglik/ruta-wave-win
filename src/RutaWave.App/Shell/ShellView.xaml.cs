using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using RutaWave.App.Browse;
using RutaWave.App.Entity;
using RutaWave.App.Library;
using RutaWave.App.PlayerPage;
using RutaWave.App.Search;
using RutaWave.App.Theme;
using RutaWave.AppSettings;
using RutaWave.Auth;
using RutaWave.Presentation.Account;
using RutaWave.Presentation.Browse;
using RutaWave.Presentation.Entity;
using RutaWave.Presentation.Library;
using RutaWave.Presentation.Localization;
using RutaWave.Presentation.Navigation;
using RutaWave.Presentation.NowPlaying;
using RutaWave.Presentation.Shell;

namespace RutaWave.App.Shell;

/// <summary>
/// The title bar, the sidebar and one frame per section (macOS <c>ShellView</c>, <c>TopBar</c> and <c>SidebarView</c>).
/// Everything shown follows <see cref="ShellViewModel"/> and its <see cref="NavigationModel"/>.
/// </summary>
public sealed partial class ShellView : UserControl
{
    private readonly ShellViewModel _shell;
    private readonly NowPlayingViewModel _nowPlaying;
    private readonly IStrings _strings;
    private readonly AccountPanel _accountPanel;
    private readonly Flyout _accountFlyout;
    private readonly PlaybackItemHost _items;
    private readonly PageContext _pages;
    private readonly Dictionary<SidebarSection, (Frame Frame, SectionPages<RoutePage> Pages)> _sections = [];
    private readonly Dictionary<SidebarSection, int> _scrollToTopSeen = [];
    private readonly TrackTabsModel _trackTabs;
    private readonly Preferences _preferences;
    private PlayerPageView? _playerPage;
    private SidebarSection? _shownSection;
    private bool _isNewPlaylistPresented;

    /// <param name="showDialog">Shows a dialog of a page once no other one is open.</param>
    /// <param name="share">Opens the Windows share dialog with a title and an address.</param>
    public ShellView(
        ShellViewModel shell,
        NowPlayingViewModel nowPlaying,
        TrackTabsLoader trackTabs,
        ToastCenter toasts,
        Preferences preferences,
        IStrings strings,
        Func<Func<ContentDialog>, Task<ContentDialogResult>> showDialog,
        Action<string, Uri> share)
    {
        InitializeComponent();
        _shell = shell;
        _nowPlaying = nowPlaying;
        _trackTabs = new TrackTabsModel(trackTabs);
        _preferences = preferences;
        _strings = strings;
        GuestPrompt = new GuestPrompt(shell, strings);
        _items = new PlaybackItemHost(nowPlaying, shell, GuestPrompt, toasts, share, strings);
        _pages = new PageContext(_items, nowPlaying, shell.Navigation, toasts, showDialog, share, preferences);
        _accountPanel = new AccountPanel(shell, strings);
        _accountFlyout = MakeAccountFlyout(_accountPanel);
        _accountFlyout.Closed += (_, _) => _shell.IsAccountPresented = false;

        SetLabel(SidebarButton, StringKeys.ToggleSidebar);
        SetLabel(GoButton, StringKeys.Go);
        SetLabel(BackButton, StringKeys.Back);
        SetLabel(ForwardButton, StringKeys.Forward);
        SetLabel(AvatarButton, StringKeys.Account);
        SignInButton.Content = strings.GetString(StringKeys.SignIn);
        SearchBox.Attach(shell, nowPlaying, strings);
        GuestBannerText.Text = strings.GetString(StringKeys.CouldntReachYouTubeMusic);
        GuestBannerRetry.Content = strings.GetString(StringKeys.Retry);
        FillGoMenu();
        Sidebar.Attach(shell, nowPlaying, _items, strings, GuestPrompt, showDialog);
        Toast.Attach(toasts, strings);
        PlayerBar.Attach(nowPlaying, shell.Navigation, preferences, _items, GuestPrompt, strings);

        nowPlaying.PropertyChanged += OnNowPlayingChanged;
        shell.PropertyChanged += OnShellChanged;
        shell.Navigation.PropertyChanged += OnNavigationChanged;
        shell.Account.PropertyChanged += OnAccountChanged;
        shell.Session.PropertyChanged += OnSessionChanged;

        ContentHost.FocusInstead = isForward => isForward
            ? _playerPage is { } page ? FocusManager.FindFirstFocusableElement(page) : null
            : FocusManager.FindLastFocusableElement(AppTitleBar);

        UpdateSidebar();
        UpdateNavigationButtons();
        UpdateAccount();
        UpdateGuestBanner();
        ShowCurrentPage();
    }

    /// <summary>The player page closed with the focus in it, which now belongs to nothing on screen.</summary>
    public event EventHandler? FocusReleased;

    /// <summary>For account-only actions of any page.</summary>
    internal GuestPrompt GuestPrompt { get; }

    /// <summary>For <c>Window.SetTitleBar</c>.</summary>
    public UIElement TitleBarElement => AppTitleBar;

    /// <summary>A full-window message covers the shell; the title bar stays so that the window can still be dragged.</summary>
    public bool IsCovered
    {
        get;
        set
        {
            field = value;
            Visibility visibility = VisibleIf(!value);
            Split.Visibility = visibility;
            LeadingControls.Visibility = visibility;
            SearchBox.Visibility = visibility;
            BottomOverlay.Visibility = visibility;
            TrailingControls.Visibility = visibility;
        }
    }

    public SearchField Search => SearchBox;

    private bool IsPlayerBarVisible => PlayerBar.Visibility == Visibility.Visible;

    /// <summary>A button at the end of the sidebar, for the debug windows.</summary>
    public void AddDebugEntry(string title, Action open)
    {
        Button button = new() { Content = title, Style = AppResources.Style("LinkButtonStyle") };
        button.Click += (_, _) => open();
        DebugEntries.Children.Add(button);
    }

    /// <summary>Esc on the player page. False when it is not open.</summary>
    public bool EscapePlayerPage() => _playerPage?.Escape() == true;

    public void Close()
    {
        _playerPage?.Close();
        Toast.Close();
        Sidebar.Close();
        PlayerBar.Close();
        SearchBox.Close();
        _items.Close();
        _nowPlaying.PropertyChanged -= OnNowPlayingChanged;
        _shell.PropertyChanged -= OnShellChanged;
        _shell.Navigation.PropertyChanged -= OnNavigationChanged;
        _shell.Account.PropertyChanged -= OnAccountChanged;
        _shell.Session.PropertyChanged -= OnSessionChanged;
    }

    // ---- Model changes ----

    private void OnShellChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ShellViewModel.IsSidebarVisible) or nameof(ShellViewModel.IsNarrow):
                UpdateSidebar();
                break;
            case nameof(ShellViewModel.CanGoBack):
                UpdateNavigationButtons();
                break;
            case nameof(ShellViewModel.ContentGeneration):
                // Nothing of the previous identity stays on screen; the stacks live in the navigation model.
                foreach ((_, SectionPages<RoutePage> pages) in _sections.Values)
                {
                    pages.Clear();
                }

                ResetPlayerPage();
                ShowCurrentPage();
                break;
            case nameof(ShellViewModel.ShowsGuestBanner):
                UpdateGuestBanner();
                break;
            case nameof(ShellViewModel.IsAccountPresented):
                PresentAccount(_shell.IsAccountPresented);
                break;
            case nameof(ShellViewModel.IsSignedIn) or nameof(ShellViewModel.AvatarUrl) or nameof(ShellViewModel.CanSignIn)
                or nameof(ShellViewModel.ActivePageId) or nameof(ShellViewModel.HasSignOutError):
                UpdateAccount();
                break;
        }
    }

    private void OnNavigationChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(NavigationModel.Selection) or nameof(NavigationModel.Paths):
                ShowCurrentPage();
                break;
            case nameof(NavigationModel.IsShowingSearch):
                Sidebar.SyncSelection();
                break;
            case nameof(NavigationModel.CanGoForward):
                UpdateNavigationButtons();
                break;
            case nameof(NavigationModel.IsPlayerPagePresented):
                PresentPlayerPage();
                break;
            case nameof(NavigationModel.NewPlaylistRequests):
                _ = ShowNewPlaylistAsync();
                break;
            case nameof(NavigationModel.ScrollToTopRequests):
                ScrollToTopIfRequested();
                break;
        }
    }

    private void OnNowPlayingChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(NowPlayingViewModel.Song) or nameof(NowPlayingViewModel.IsStarting):
                UpdatePlayerBar();
                if (_nowPlaying.Song is not null)
                {
                    _ = MakePlayerPage();
                }

                break;
        }
    }

    private void OnAccountChanged(object? sender, PropertyChangedEventArgs e) => _accountPanel.Update();

    private void OnSessionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AuthSession.IsSigningOut))
        {
            _accountPanel.Update();
        }
    }

    // ---- Sidebar ----

    private void FillGoMenu()
    {
        foreach (SidebarSection section in SidebarSections.All)
        {
            string title = _strings.GetString(section.TitleKey());
            MenuFlyoutItem item = new() { Text = title, Icon = MakeIcon(section) };
            item.Click += (_, _) => _shell.Navigation.Select(section);
            GoMenu.Items.Add(item);
        }
    }

    private static FontIcon MakeIcon(SidebarSection section) =>
        new() { Glyph = section.Glyph(), FontSize = AppResources.Get<double>("IconRowSize") };

    private void UpdateSidebar()
    {
        Split.IsPaneOpen = _shell.IsSidebarVisible;
        GoButton.Visibility = VisibleIf(!_shell.IsSidebarVisible);
        SearchBox.Width = AppResources.Get<double>(_shell.IsNarrow ? "SearchFieldCompactWidth" : "SearchFieldIdealWidth");
    }

    /// <summary>A guest is asked to sign in at the button, or at the title bar's own while the sidebar is hidden.</summary>
    private async Task ShowNewPlaylistAsync()
    {
        bool isAllowed = _shell.IsSidebarVisible
            ? Sidebar.AllowsNewPlaylist()
            : GuestPrompt.Allows(SignInButton, StringKeys.SignInToCreatePlaylists);
        if (!isAllowed || _isNewPlaylistPresented)
        {
            return;
        }

        _isNewPlaylistPresented = true;
        try
        {
            PlaylistEditorViewModel editor = PlaylistEditorViewModel.ForNew(
                new NewPlaylistDraft(VideoIds: [.. _shell.Navigation.PendingPlaylistVideoIds]), _shell.CreatePlaylistAsync, _strings);
            _ = await _pages.ShowDialog(() => PlaylistDialog.Make(editor, _strings));
        }
        finally
        {
            _isNewPlaylistPresented = false;
        }
    }

    // ---- Pages ----

    private void ShowCurrentPage()
    {
        SidebarSection section = _shell.Navigation.Selection;
        if (!_sections.TryGetValue(section, out (Frame Frame, SectionPages<RoutePage> Pages) shown))
        {
            shown = (new Frame(), new SectionPages<RoutePage>(route => MakePage(section, route)));
            _sections[section] = shown;
            FrameHost.Children.Add(shown.Frame);
        }

        (RoutePage page, PageTransition transition) = shown.Pages.Show(_shell.Navigation.PathFor(section));
        if (!ReferenceEquals(shown.Frame.Content, page))
        {
            // The frame only hosts the page: its own history would be a second source of truth, and its cache keeps one page per type.
            shown.Frame.ContentTransitions = section == _shownSection ? MakeTransitions(transition) : null;
            shown.Frame.Content = page;
        }

        if (section != _shownSection)
        {
            _shownSection = section;
            foreach ((SidebarSection other, (Frame frame, _)) in _sections)
            {
                frame.Visibility = VisibleIf(other == section);
            }
        }

        GoIcon.Glyph = section.Glyph();
        ApplyLayout();
        Sidebar.SyncSelection();
    }

    private static TransitionCollection? MakeTransitions(PageTransition transition)
    {
        if (transition == PageTransition.None || !MotionHelper.AreAnimationsEnabled)
        {
            return null;
        }

        double offset = AppResources.Get<double>("PagePushOffset");
        return
        [
            new EntranceThemeTransition
            {
                FromHorizontalOffset = transition == PageTransition.Push ? offset : -offset,
                FromVerticalOffset = 0,
            },
        ];
    }

    private RoutePage MakePage(SidebarSection section, Route? route)
    {
        BrowseViewModel? shelves = route is not null ? _shell.Browse.ModelFor(route)
            : section == SidebarSection.Home ? _shell.Browse.Home
            : section == SidebarSection.Explore ? _shell.Browse.Explore
            : null;
        if (shelves is not null)
        {
            return new ShelvesPage(shelves, _items, isPushed: route is not null);
        }

        if (route is not null && _shell.Browse.SearchModelFor(route) is { } search)
        {
            return new SearchPage(search, _shell.Navigation, _items);
        }

        // Podcast shows are row 4.14.
        if (route is not null && route is not Route.Podcast && _shell.Browse.EntityModelFor(route) is { } entity)
        {
            return new EntityScreen(entity, route, _pages);
        }

        if (route is null && section.RequiresAccount() && !_shell.IsSignedIn)
        {
            return new MessagePage(
                _strings.GetString(StringKeys.EnjoyYourFavouriteMusic),
                _strings.GetString(section == SidebarSection.Podcasts
                    ? StringKeys.SignInToSeeYourSavedPodcastsAndEpisodesForLater
                    : StringKeys.SignInToSeeYourPlaylistsSongsAlbumsAndArtistsInOnePlace),
                _strings.GetString(StringKeys.SignIn),
                _shell.RequestSignIn);
        }

        if (route is Route.History)
        {
            return new HistoryPage(_shell.Browse.History, _pages);
        }

        if (route is null && section == SidebarSection.Library)
        {
            return new LibraryPage(_shell.Browse.Library, _pages);
        }

        // Podcasts are row 4.14.
        return new MessagePage(_strings.GetString(route?.TitleKey ?? section.TitleKey()), _strings.GetString(StringKeys.ComingSoon));
    }

    // ---- The player page ----

    /// <summary>Built with the first track: building it at the moment it opens would hold up the slide.</summary>
    private PlayerPageView MakePlayerPage()
    {
        if (_playerPage is null)
        {
            _playerPage = new PlayerPageView(
                new PlayerPageViewModel(_nowPlaying, _shell.Navigation, _trackTabs, _preferences), _nowPlaying, _shell.Navigation, _items);
            ContentColumn.Children.Add(_playerPage);
            ApplyLayout();
        }

        return _playerPage;
    }

    private void ResetPlayerPage()
    {
        _playerPage?.Close();
        _trackTabs.Reset();
        if (_playerPage is { } old)
        {
            _ = ContentColumn.Children.Remove(old);
            _playerPage = null;
            MakePlayerPage().Present(_shell.Navigation.IsPlayerPagePresented, ContentColumn.ActualHeight, isAnimated: false);
        }
    }

    private void PresentPlayerPage()
    {
        bool isPresented = _shell.Navigation.IsPlayerPagePresented;
        PlayerPageView page = MakePlayerPage();
        if (isPresented)
        {
            page.Present(true, ContentColumn.ActualHeight);
            // The sidebar leaves the tab order too, but its focused row could still take the arrows.
            if (HasFocus(Split) && !HasFocus(page))
            {
                page.FocusPage();
            }
        }
        else if (HasFocus(page))
        {
            FocusReleased?.Invoke(this, EventArgs.Empty);
        }

        ContentHost.IsCovered = SidebarHost.IsCovered = isPresented;
        page.Present(isPresented, ContentColumn.ActualHeight);
    }

    private bool HasFocus(UIElement part)
    {
        for (DependencyObject? element = XamlRoot is null ? null : FocusManager.GetFocusedElement(XamlRoot) as DependencyObject;
            element is not null;
            element = VisualTreeHelper.GetParent(element))
        {
            if (ReferenceEquals(element, part))
            {
                return true;
            }
        }

        return false;
    }

    private void UpdatePlayerBar()
    {
        bool isVisible = _nowPlaying.Song is not null || _nowPlaying.IsStarting;
        if (isVisible == IsPlayerBarVisible)
        {
            return;
        }

        PlayerBar.Visibility = VisibleIf(isVisible);
        // The bar lies over the sidebar too.
        SidebarHost.Padding = new Thickness(0, 0, 0, isVisible ? AppResources.Get<double>("PlayerBarBottomClearance") : 0);
        ApplyLayout();
    }

    private void ApplyLayout()
    {
        double bottom = IsPlayerBarVisible ? AppResources.Get<double>("PlayerBarBottomClearance") : 0;
        _playerPage?.BottomClearance = bottom;
        if (_shownSection is not { } section || _sections[section].Frame.Content is not RoutePage page)
        {
            return;
        }

        double banner = GuestBanner.Visibility == Visibility.Visible ? GuestBanner.ActualHeight : 0;
        page.ApplyLayout(new PageLayout(
            WindowLayout.PageWidthStep(FrameHost.ActualWidth),
            AppResources.Get<double>("TitleBarHeight") + banner,
            bottom));
    }

    private void ScrollToTopIfRequested()
    {
        foreach ((SidebarSection section, int count) in _shell.Navigation.ScrollToTopRequests)
        {
            if (_scrollToTopSeen.GetValueOrDefault(section) != count)
            {
                _scrollToTopSeen[section] = count;
                if (_sections.TryGetValue(section, out (Frame Frame, SectionPages<RoutePage> Pages) shown))
                {
                    (shown.Frame.Content as RoutePage)?.ScrollToTop();
                }
            }
        }
    }

    private void OnFrameHostSizeChanged(object sender, SizeChangedEventArgs e) => ApplyLayout();

    private void OnBannerSizeChanged(object sender, SizeChangedEventArgs e) => ApplyLayout();

    private void UpdateGuestBanner()
    {
        GuestBanner.Visibility = VisibleIf(_shell.ShowsGuestBanner);
        ApplyLayout();
    }

    // ---- Title bar ----

    // A button disabled while focused would pass the focus to the search field, which then takes the typing.
    private void UpdateNavigationButtons()
    {
        bool canGoBack = _shell.CanGoBack;
        bool canGoForward = _shell.Navigation.CanGoForward;
        BackButton.IsEnabled |= canGoBack;
        ForwardButton.IsEnabled |= canGoForward;
        if (!canGoBack && canGoForward && BackButton.FocusState is not FocusState.Unfocused and var back)
        {
            _ = ForwardButton.Focus(back);
        }
        else if (!canGoForward && canGoBack && ForwardButton.FocusState is not FocusState.Unfocused and var forward)
        {
            _ = BackButton.Focus(forward);
        }

        BackButton.IsEnabled = canGoBack;
        ForwardButton.IsEnabled = canGoForward;
    }

    private void UpdateAccount()
    {
        AvatarButton.Visibility = VisibleIf(_shell.IsSignedIn);
        SignInButton.Visibility = VisibleIf(!_shell.IsSignedIn);
        SignInButton.IsEnabled = _shell.CanSignIn;
        Avatar.Show(AvatarPicture, _shell.AvatarUrl, AppResources.Get<double>("AvatarSize"));
        _accountPanel.Update();
    }

    private void PresentAccount(bool isPresented)
    {
        if (isPresented)
        {
            _accountFlyout.ShowAt(AvatarButton);
        }
        else
        {
            _accountFlyout.Hide();
        }
    }

    private static Flyout MakeAccountFlyout(AccountPanel content)
    {
        double width = AppResources.Get<double>("AccountFlyoutWidth");
        Style presenter = new(typeof(FlyoutPresenter));
        presenter.Setters.Add(new Setter(MinWidthProperty, width));
        presenter.Setters.Add(new Setter(MaxWidthProperty, width));
        return new Flyout
        {
            Content = content,
            FlyoutPresenterStyle = presenter,
            Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.BottomEdgeAlignedRight,
        };
    }

    private void SetLabel(Button button, string key)
    {
        string label = _strings.GetString(key);
        AutomationProperties.SetName(button, label);
        ToolTipService.SetToolTip(button, label);
    }

    private static Visibility VisibleIf(bool condition) => condition ? Visibility.Visible : Visibility.Collapsed;

    private void OnToggleSidebarClick(object sender, RoutedEventArgs e) => _shell.ToggleSidebar();

    private void OnBackClick(object sender, RoutedEventArgs e) => _shell.Navigation.Back();

    private void OnForwardClick(object sender, RoutedEventArgs e) => _shell.Navigation.Forward();

    private void OnAvatarClick(object sender, RoutedEventArgs e) => _shell.IsAccountPresented = true;

    private void OnSignInClick(object sender, RoutedEventArgs e) => _shell.RequestSignIn();

    private void OnRetryGuestClick(object sender, RoutedEventArgs e) => _shell.RetryGuest();
}
