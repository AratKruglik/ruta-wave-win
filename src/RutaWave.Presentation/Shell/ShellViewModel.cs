using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using RutaWave.AppSettings;
using RutaWave.Auth;
using RutaWave.Presentation.Account;
using RutaWave.Presentation.Browse;
using RutaWave.Presentation.Library;
using RutaWave.Presentation.Localization;
using RutaWave.Presentation.Navigation;
using RutaWave.Presentation.Search;
using RutaWave.Presentation.Theme;

namespace RutaWave.Presentation.Shell;

/// <summary>
/// The main window without its controls: the sidebar rules, who the app acts as and what reloads when that changes,
/// and the sign-in and account entry points. Port of the macOS <c>RootView</c> and <c>ShellView</c>; used on the UI thread.
/// </summary>
public sealed class ShellViewModel : ObservableObject, IDisposable
{
    private readonly Preferences _preferences;
    private readonly ToastCenter _toasts;
    private readonly IStrings _strings;
    private SessionIdentity _identity;
    private bool _isStoreUnavailable;
    private bool _hasCleanupError;
    private double _width = Metrics.DefaultWindowWidth;
    private bool? _sidebarOverride;
    private byte[] _savedNavigation;
    private CancellationTokenSource? _accountLoad;
    private CancellationTokenSource? _guestLoad;
    private CancellationTokenSource? _sidebarLoad;
    private Task _accountTask = Task.CompletedTask;
    private Task _guestTask = Task.CompletedTask;
    private Task _sidebarTask = Task.CompletedTask;

    public ShellViewModel(
        AuthSession session, Preferences preferences, NavigationModel navigation, AccountViewModel account, GuestModel guest,
        BrowseStore browse, SidebarViewModel sidebar, SearchFieldViewModel searchField, ToastCenter toasts, IStrings strings)
    {
        Session = session;
        Navigation = navigation;
        Account = account;
        Guest = guest;
        Browse = browse;
        Sidebar = sidebar;
        SearchField = searchField;
        _toasts = toasts;
        _strings = strings;
        _preferences = preferences;
        _identity = session.Identity;
        _isStoreUnavailable = IsStoreUnavailable;
        _savedNavigation = NavigationJson();
        IsSigningIn = session.IsSessionExpired;

        session.PropertyChanged += OnSessionChanged;
        navigation.PropertyChanged += OnNavigationChanged;
        account.PropertyChanged += OnAccountChanged;
        guest.PropertyChanged += OnGuestChanged;
        browse.PlaylistsChanged += OnPlaylistsChanged;
        Load();
        UpdateBrowseReady();
    }

    public AuthSession Session { get; }

    public NavigationModel Navigation { get; }

    public AccountViewModel Account { get; }

    public GuestModel Guest { get; }

    public BrowseStore Browse { get; }

    /// <summary>The user's playlists.</summary>
    public SidebarViewModel Sidebar { get; }

    public SearchFieldViewModel SearchField { get; }

    public bool IsNarrow => WindowLayout.IsNarrow(_width);

    public bool IsSidebarVisible => WindowLayout.IsSidebarVisible(_width, _sidebarOverride, _preferences.SidebarCollapsed);

    /// <summary>The player page covers the content, so the keyboard and Narrator must not reach what is beside it.</summary>
    public bool IsSidebarReachable => !Navigation.IsPlayerPagePresented;

    /// <summary>Back also closes the player page.</summary>
    public bool CanGoBack => Navigation.CanGoBack || Navigation.IsPlayerPagePresented;

    public bool IsSignedIn => Session.State.IsSignedIn;

    public bool IsStoreUnavailable => Session.State is AuthState.StoreUnavailable;

    /// <summary>The playlist whose page shows; a search page, or one opened from it, belongs to no row of the sidebar.</summary>
    public string? SelectedPlaylistId =>
        !Navigation.IsShowingSearch && Navigation.PathFor(Navigation.Selection) is { Count: > 0 } path
        && path[^1] is Route.Playlist { BrowseId: var browseId }
            ? browseId
            : null;

    public string? ActivePageId => Session.Channel?.PageId;

    public Uri? AvatarUrl => Account.State is AccountState.Loaded { Info: var info } ? info.AvatarUrl : null;

    public bool ShowsGuestBanner => !IsSignedIn && !IsStoreUnavailable && Guest.State == GuestState.Failed;

    public bool HasSignOutError => Session.SignOutError is not null || _hasCleanupError;

    /// <summary>Grows when the identity changes: pages and the sidebar are then built again, the stacks stay.</summary>
    public int ContentGeneration { get; private set; }

    /// <summary>The sign-in dialog is wanted; <see cref="EndSignInAsync"/> follows its closing.</summary>
    public bool IsSigningIn
    {
        get;
        private set => SetProperty(ref field, value);
    }

    public bool IsAccountPresented
    {
        get;
        set => SetProperty(ref field, value);
    }

    /// <summary>The dialog shares the web profile that a sign-out or a closed dialog wipes.</summary>
    public bool CanSignIn => !IsSignedIn && !Session.IsSigningOut;

    /// <summary>The account, guest and sidebar loads under way; never faults.</summary>
    public Task Loading => Task.WhenAll(_accountTask, _guestTask, _sidebarTask);

    public void Dispose()
    {
        Session.PropertyChanged -= OnSessionChanged;
        Navigation.PropertyChanged -= OnNavigationChanged;
        Account.PropertyChanged -= OnAccountChanged;
        Guest.PropertyChanged -= OnGuestChanged;
        Browse.PlaylistsChanged -= OnPlaylistsChanged;
        _accountLoad?.Cancel();
        _accountLoad?.Dispose();
        _accountLoad = null;
        _guestLoad?.Cancel();
        _guestLoad?.Dispose();
        _guestLoad = null;
        _sidebarLoad?.Cancel();
        _sidebarLoad?.Dispose();
        _sidebarLoad = null;
    }

    /// <summary>The window's content width in effective pixels.</summary>
    public void SetWidth(double width)
    {
        bool wasVisible = IsSidebarVisible;
        bool crosses = WindowLayout.CrossesCollapseThreshold(_width, width);
        if (crosses)
        {
            _sidebarOverride = null;
        }

        _width = width;
        if (crosses)
        {
            OnPropertyChanged(nameof(IsNarrow));
        }

        if (wasVisible != IsSidebarVisible)
        {
            OnPropertyChanged(nameof(IsSidebarVisible));
        }
    }

    /// <summary>Below the threshold the choice lasts until the window crosses it; above, it is the saved preference.</summary>
    public void ToggleSidebar()
    {
        bool isVisible = !IsSidebarVisible;
        if (IsNarrow)
        {
            _sidebarOverride = isVisible;
        }
        else
        {
            _sidebarOverride = null;
            _preferences.SidebarCollapsed = !isVisible;
        }

        OnPropertyChanged(nameof(IsSidebarVisible));
    }

    public void RequestSignIn()
    {
        if (CanSignIn)
        {
            IsSigningIn = true;
        }
    }

    /// <summary>Call when the dialog has closed. Unless the user signed in, what Google left in the web profile is wiped.</summary>
    public Task EndSignInAsync()
    {
        IsSigningIn = false;
        return Session.CancelSignInAsync();
    }

    public void SelectIdentity(AccountIdentity identity)
    {
        IsAccountPresented = false;
        Session.SelectChannel(identity.PageId is { } pageId ? new SelectedChannel(pageId, identity.Name) : null);
    }

    public void OpenHistory()
    {
        IsAccountPresented = false;
        Navigation.Push(new Route.History());
    }

    /// <param name="isFromKeyboard">The arrow keys walk through the playlists without stacking a page for each.</param>
    public void OpenPlaylist(string browseId, bool isFromKeyboard)
    {
        Route.Playlist route = new(browseId);
        if (SelectedPlaylistId == browseId)
        {
            Navigation.IsPlayerPagePresented = false;
        }
        else if (isFromKeyboard && SelectedPlaylistId is not null)
        {
            Navigation.ReplaceLast(route);
        }
        else
        {
            Navigation.Push(route);
        }
    }

    /// <summary>Never throws. Tells whether the dialog may close: the playlist exists, or may exist and must not be sent again.</summary>
    public async Task<bool> CreatePlaylistAsync(NewPlaylistDraft draft)
    {
        switch (await Sidebar.CreateAsync(draft))
        {
            case PlaylistCreation.Created { BrowseId: var browseId }:
                Browse.LibraryChanged();
                Navigation.Push(new Route.Playlist(browseId));
                return true;
            case PlaylistCreation.MayExist:
                Browse.LibraryChanged();
                _toasts.Show(_strings.GetString(StringKeys.ThePlaylistMayHaveBeenCreated));
                RetrySidebar();
                return true;
            case PlaylistCreation.Failed:
                _toasts.Show(_strings.GetString(StringKeys.CouldntCreateThePlaylist));
                return false;
            default:
                return false;
        }
    }

    /// <param name="deletes">Deletes the user's own playlist; otherwise takes it out of the library.</param>
    public async Task RemovePlaylistAsync(string browseId, bool deletes)
    {
        if (await (deletes ? Sidebar.DeleteAsync(browseId) : Sidebar.RemoveFromLibraryAsync(browseId)))
        {
            Browse.PlaylistRemoved(browseId, deletes);
        }
    }

    /// <summary>Never throws; a failure shows as <see cref="HasSignOutError"/>.</summary>
    public async Task SignOutAsync()
    {
        SetCleanupError(false);
        try
        {
            await Session.SignOutAsync();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            SetCleanupError(true);
        }
    }

    public void RetryAccount()
    {
        _accountLoad?.Cancel();
        _accountLoad?.Dispose();
        _accountLoad = new CancellationTokenSource();
        _accountTask = Account.LoadAsync(Session, _accountLoad.Token);
    }

    public void RetryGuest()
    {
        _guestLoad?.Cancel();
        _guestLoad?.Dispose();
        _guestLoad = null;
        if (IsSignedIn)
        {
            _guestTask = Task.CompletedTask;
            return;
        }

        _guestLoad = new CancellationTokenSource();
        _guestTask = Guest.ConnectAsync(_guestLoad.Token);
    }

    public void RetrySidebar()
    {
        _sidebarLoad?.Cancel();
        _sidebarLoad?.Dispose();
        _sidebarLoad = new CancellationTokenSource();
        _sidebarTask = Sidebar.LoadAsync(_sidebarLoad.Token);
    }

    private void Load()
    {
        RetrySidebar();
        if (!IsStoreUnavailable)
        {
            RetryAccount();
            RetryGuest();
        }
    }

    private void OnSessionChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(AuthSession.State):
                OnPropertyChanged(nameof(IsStoreUnavailable));
                OnPropertyChanged(nameof(ShowsGuestBanner));
                OnPropertyChanged(nameof(CanSignIn));
                // Another identity gets pages of its own first: the old ones must not load with its session.
                if (_identity == Session.Identity)
                {
                    UpdateBrowseReady();
                }

                break;
            case nameof(AuthSession.Identity):
                FollowIdentity();
                break;
            case nameof(AuthSession.IsSigningOut):
                OnPropertyChanged(nameof(CanSignIn));
                break;
            case nameof(AuthSession.SignOutError):
                OnPropertyChanged(nameof(HasSignOutError));
                break;
            case nameof(AuthSession.IsSessionExpired) when Session.IsSessionExpired:
                IsSigningIn = true;
                break;
        }
    }

    private void FollowIdentity()
    {
        bool storeBecameAvailable = _isStoreUnavailable && !IsStoreUnavailable;
        _isStoreUnavailable = IsStoreUnavailable;
        if (_identity == Session.Identity)
        {
            if (storeBecameAvailable)
            {
                Load();
            }

            return;
        }

        _identity = Session.Identity;
        if (_identity.IsSignedIn)
        {
            IsSigningIn = false;
            SetCleanupError(false);
        }
        else
        {
            IsAccountPresented = false;
            Navigation.DropAccountRoutes();
        }

        Browse.Reset();
        Sidebar.Reset();
        SearchField.Reset();
        Navigation.DropIdentityRoutes();
        SaveNavigation();
        Guest.Reset();
        UpdateBrowseReady();
        ContentGeneration++;
        OnPropertyChanged(nameof(IsSignedIn));
        OnPropertyChanged(nameof(ActivePageId));
        OnPropertyChanged(nameof(ContentGeneration));
        Load();
    }

    private void OnNavigationChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(NavigationModel.Selection) or nameof(NavigationModel.Paths):
                SaveNavigation();
                break;
            case nameof(NavigationModel.CanGoBack):
                OnPropertyChanged(nameof(CanGoBack));
                break;
            case nameof(NavigationModel.IsPlayerPagePresented):
                OnPropertyChanged(nameof(CanGoBack));
                OnPropertyChanged(nameof(IsSidebarReachable));
                break;
        }
    }

    private void OnAccountChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AccountViewModel.State))
        {
            OnPropertyChanged(nameof(AvatarUrl));
        }
    }

    private void OnGuestChanged(object? sender, PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(ShowsGuestBanner));
        UpdateBrowseReady();
    }

    private void OnPlaylistsChanged(object? sender, PlaylistsChangedEventArgs e)
    {
        if (e.Change is { } change)
        {
            Sidebar.ApplyLibraryChange(change.Playlist, change.IsSaved);
        }

        RetrySidebar();
    }

    private void UpdateBrowseReady() => Browse.SetReady(IsSignedIn || Guest.State == GuestState.Connected);

    private byte[] NavigationJson() => Navigation.Snapshot(IsSignedIn).ToJson();

    private void SaveNavigation()
    {
        byte[] json = NavigationJson();
        if (!json.AsSpan().SequenceEqual(_savedNavigation))
        {
            _savedNavigation = json;
            _preferences.NavigationState = json;
        }
    }

    private void SetCleanupError(bool value)
    {
        _hasCleanupError = value;
        OnPropertyChanged(nameof(HasSignOutError));
    }
}
