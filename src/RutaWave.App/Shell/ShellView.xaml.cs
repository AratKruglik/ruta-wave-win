using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;
using RutaWave.App.Browse;
using RutaWave.App.Entity;
using RutaWave.App.Search;
using RutaWave.App.Theme;
using RutaWave.AppSettings;
using RutaWave.Auth;
using RutaWave.Presentation.Account;
using RutaWave.Presentation.Browse;
using RutaWave.Presentation.Entity;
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
    private readonly Dictionary<SidebarSection, ListViewItem> _rows = [];
    private readonly Dictionary<SidebarSection, (Frame Frame, SectionPages<RoutePage> Pages)> _sections = [];
    private readonly Dictionary<SidebarSection, int> _scrollToTopSeen = [];
    private SidebarSection? _shownSection;
    private SidebarSection? _selectedByList;

    /// <param name="showDialog">Shows a dialog of a page once no other one is open.</param>
    /// <param name="share">Opens the Windows share dialog with a title and an address.</param>
    public ShellView(
        ShellViewModel shell,
        NowPlayingViewModel nowPlaying,
        ToastCenter toasts,
        Preferences preferences,
        IStrings strings,
        Func<Func<ContentDialog>, Task<ContentDialogResult>> showDialog,
        Action<string, Uri> share)
    {
        InitializeComponent();
        _shell = shell;
        _nowPlaying = nowPlaying;
        _strings = strings;
        GuestPrompt = new GuestPrompt(shell, strings);
        _items = new PlaybackItemHost(nowPlaying, shell.Navigation, GuestPrompt, strings);
        _pages = new PageContext(_items, nowPlaying, shell.Navigation, toasts, showDialog, share);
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
        AddSections();
        Toast.Attach(toasts, strings);
        PlayerBar.Attach(nowPlaying, shell.Navigation, preferences, GuestPrompt, strings);

        nowPlaying.PropertyChanged += OnNowPlayingChanged;
        shell.PropertyChanged += OnShellChanged;
        shell.Navigation.PropertyChanged += OnNavigationChanged;
        shell.Account.PropertyChanged += OnAccountChanged;
        shell.Session.PropertyChanged += OnSessionChanged;

        UpdateSidebar();
        UpdateNavigationButtons();
        UpdateAccount();
        UpdateGuestBanner();
        ShowCurrentPage();
    }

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

    public void Close()
    {
        Toast.Close();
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
            case nameof(ShellViewModel.IsSidebarVisible) or nameof(ShellViewModel.IsNarrow) or nameof(ShellViewModel.IsSidebarReachable):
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
                SyncSelectedRow();
                break;
            case nameof(NavigationModel.CanGoForward):
                UpdateNavigationButtons();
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
                break;
            case nameof(NowPlayingViewModel.IsLyricsUnavailable)
                when _nowPlaying.IsLyricsUnavailable && _shell.Navigation.PlayerPageTab == PlayerPageTab.Lyrics:
                _shell.Navigation.PlayerPageTab = PlayerPageTab.UpNext;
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

    private void AddSections()
    {
        foreach (SidebarSection section in SidebarSections.All)
        {
            string title = _strings.GetString(section.TitleKey());
            StackPanel content = new()
            {
                Orientation = Orientation.Horizontal,
                Spacing = AppResources.Get<double>("Space12"),
            };
            content.Children.Add(MakeIcon(section));
            content.Children.Add(new TextBlock
            {
                Text = title,
                Style = AppResources.Style("NavTextStyle"),
                VerticalAlignment = VerticalAlignment.Center,
            });
            ListViewItem row = new() { Content = content, Style = AppResources.Style("SidebarListViewItemStyle") };
            AutomationProperties.SetName(row, title);
            _rows[section] = row;
            SectionList.Items.Add(row);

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
        foreach (ListViewItem row in _rows.Values)
        {
            row.IsTabStop = _shell.IsSidebarReachable;
            AutomationProperties.SetAccessibilityView(row, _shell.IsSidebarReachable ? AccessibilityView.Content : AccessibilityView.Raw);
        }
    }

    /// <summary>A search page, or one opened from it, belongs to no row.</summary>
    private ListViewItem? ExpectedRow => _shell.Navigation.IsShowingSearch ? null : _rows[_shell.Navigation.Selection];

    private void SyncSelectedRow()
    {
        if (!ReferenceEquals(SectionList.SelectedItem, ExpectedRow))
        {
            SectionList.SelectedItem = ExpectedRow;
        }
    }

    // The arrow keys move the selection and so open the section, as on macOS.
    private void OnSectionSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ReferenceEquals(SectionList.SelectedItem, ExpectedRow))
        {
            return;
        }

        if (SectionOf(SectionList.SelectedItem) is { } section)
        {
            _selectedByList = section;
            _ = DispatcherQueue.TryEnqueue(() => _selectedByList = null);
            _shell.Navigation.Select(section);
        }

        SyncSelectedRow();
    }

    // Selecting the active section again pops it to its root, so a click already handled as a selection must not count twice.
    private void OnSectionClick(object sender, ItemClickEventArgs e)
    {
        if (SectionOf(e.ClickedItem) is { } section && _selectedByList != section)
        {
            _shell.Navigation.Select(section);
        }
    }

    /// <param name="item">A row, or its content: a click reports the latter.</param>
    private SidebarSection? SectionOf(object? item)
    {
        foreach ((SidebarSection section, ListViewItem row) in _rows)
        {
            if (item is not null && (ReferenceEquals(row, item) || ReferenceEquals(row.Content, item)))
            {
                return section;
            }
        }

        return null;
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
        SyncSelectedRow();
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

        // Rows 4.10 to 4.14 replace these with the real pages.
        return new MessagePage(_strings.GetString(route?.TitleKey ?? section.TitleKey()), _strings.GetString(StringKeys.ComingSoon));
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
        if (_shownSection is not { } section || _sections[section].Frame.Content is not RoutePage page)
        {
            return;
        }

        double banner = GuestBanner.Visibility == Visibility.Visible ? GuestBanner.ActualHeight : 0;
        page.ApplyLayout(new PageLayout(
            WindowLayout.PageWidthStep(FrameHost.ActualWidth),
            AppResources.Get<double>("TitleBarHeight") + banner,
            IsPlayerBarVisible ? AppResources.Get<double>("PlayerBarBottomClearance") : 0));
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
