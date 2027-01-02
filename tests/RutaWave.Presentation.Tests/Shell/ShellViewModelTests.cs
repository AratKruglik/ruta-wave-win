using RutaWave.AppSettings;
using RutaWave.Auth;
using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Account;
using RutaWave.Presentation.Browse;
using RutaWave.Presentation.Navigation;
using RutaWave.Presentation.Search;
using RutaWave.Presentation.Shell;
using RutaWave.Presentation.Tests.Account;
using RutaWave.Presentation.Tests.Entity;
using RutaWave.Presentation.Tests.Localization;
using RutaWave.Presentation.Tests.Search;
using Xunit;

namespace RutaWave.Presentation.Tests.Shell;

public sealed class ShellViewModelTests : IDisposable
{
    private static readonly AccountInfo Info = new("Ann", "@ann", new Uri("https://yt3.ggpht.com/a"));
    private static readonly AccountIdentity Personal = new("Ann", null, null);
    private static readonly AccountIdentity Brand = new("Test Channel", null, "123");

    private readonly FakeSessionStore _store = new();
    private readonly FakeSessionCleaner _cleaner = new();
    private readonly Preferences _preferences = new(new InMemorySettingsStore());
    private readonly List<string?> _accountLoads = [];
    private readonly List<ShellViewModel> _created = [];
    private AccountSwitcher _switcher = new([Personal, Brand], IsComplete: true);
    private Func<Task<AccountInfo>> _fetch = () => Task.FromResult(Info);
    private Func<Task> _connect = () => Task.CompletedTask;
    private int _connects;

    public void Dispose() => _created.ForEach(shell => shell.Dispose());

    private ShellViewModel Make(bool signedIn = false)
    {
        if (signedIn)
        {
            _store.Data = SessionCookies.Encode([.. Fakes.SessionCookieSet]);
        }

        AuthSession session = new(_store, _cleaner, new PreferencesChannelStore(_preferences));
        ToastCenter toasts = new();
        DictionaryStrings strings = DictionaryStrings.FromResw("en-US");
        ShellViewModel shell = new(
            session,
            _preferences,
            NavigationModel.Restored(_preferences.NavigationState, session.State.IsSignedIn),
            new AccountViewModel((_, _) => Task.FromResult(_switcher), (_, pageId, _) =>
            {
                _accountLoads.Add(pageId);
                return _fetch();
            }),
            new GuestModel(_ =>
            {
                _connects++;
                return _connect();
            }),
            new BrowseStore(
                new BrowseLoader((_, _) => Task.FromException<ChartsPage>(new HttpRequestException()), (_, _) => throw new NotSupportedException()),
                SearchTestLoader.Stub,
                EntityPages.Stub,
                toasts,
                strings,
                () => session.State.IsSignedIn,
                _preferences),
            new SearchFieldViewModel(SearchTestLoader.Stub, () => session.State.IsSignedIn, () => session.Channel?.PageId, toasts, strings));
        _created.Add(shell);
        return shell;
    }

    private static void SignIn(ShellViewModel shell) => Assert.True(shell.Session.CompleteSignIn(Fakes.SessionCookieSet));

    // ---- Sidebar ----

    [Fact]
    public void TheSidebarHidesBelowTheThresholdAndReturnsAboveIt()
    {
        ShellViewModel shell = Make();
        shell.SetWidth(1280);
        Assert.True(shell.IsSidebarVisible);
        shell.SetWidth(1099);
        Assert.False(shell.IsSidebarVisible);
        Assert.True(shell.IsNarrow);
        shell.SetWidth(1100);
        Assert.True(shell.IsSidebarVisible);
        Assert.False(_preferences.SidebarCollapsed);
    }

    [Fact]
    public void AToggleBelowTheThresholdLastsUntilItIsCrossed()
    {
        ShellViewModel shell = Make();
        shell.SetWidth(900);
        shell.ToggleSidebar();
        Assert.True(shell.IsSidebarVisible);
        shell.SetWidth(950);
        Assert.True(shell.IsSidebarVisible);
        Assert.False(_preferences.SidebarCollapsed);

        shell.SetWidth(1200);
        shell.SetWidth(900);
        Assert.False(shell.IsSidebarVisible);
    }

    [Fact]
    public void AToggleAboveTheThresholdIsSaved()
    {
        ShellViewModel shell = Make();
        shell.SetWidth(1280);
        shell.ToggleSidebar();
        Assert.False(shell.IsSidebarVisible);
        Assert.True(_preferences.SidebarCollapsed);

        ShellViewModel relaunched = Make();
        relaunched.SetWidth(1280);
        Assert.False(relaunched.IsSidebarVisible);
        relaunched.ToggleSidebar();
        Assert.True(relaunched.IsSidebarVisible);
        Assert.False(_preferences.SidebarCollapsed);
    }

    [Fact]
    public void SidebarChangesAreAnnounced()
    {
        ShellViewModel shell = Make();
        shell.SetWidth(1280);
        List<string?> names = [];
        shell.PropertyChanged += (_, e) => names.Add(e.PropertyName);
        shell.SetWidth(1279);
        Assert.Empty(names);
        shell.SetWidth(900);
        Assert.Contains(nameof(ShellViewModel.IsSidebarVisible), names);
        Assert.Contains(nameof(ShellViewModel.IsNarrow), names);
    }

    [Fact]
    public void ThePlayerPageTakesTheSidebarOutOfReachAndEnablesBack()
    {
        ShellViewModel shell = Make();
        Assert.True(shell.IsSidebarReachable);
        Assert.False(shell.CanGoBack);
        shell.Navigation.IsPlayerPagePresented = true;
        Assert.False(shell.IsSidebarReachable);
        Assert.True(shell.CanGoBack);
    }

    // ---- Guest ----

    [Fact]
    public async Task AGuestConnectsAndNoAccountLoads()
    {
        ShellViewModel shell = Make();
        await shell.Loading;
        Assert.Equal(1, _connects);
        Assert.Empty(_accountLoads);
        Assert.Equal(GuestState.Connected, shell.Guest.State);
        Assert.False(shell.ShowsGuestBanner);
    }

    [Fact]
    public async Task AFailedGuestShowsTheBannerUntilRetryConnects()
    {
        _connect = () => throw new InvalidOperationException();
        ShellViewModel shell = Make();
        await shell.Loading;
        Assert.True(shell.ShowsGuestBanner);

        _connect = () => Task.CompletedTask;
        shell.RetryGuest();
        await shell.Loading;
        Assert.Equal(2, _connects);
        Assert.False(shell.ShowsGuestBanner);
    }

    [Fact]
    public async Task SigningInHidesTheGuestBanner()
    {
        _connect = () => throw new InvalidOperationException();
        ShellViewModel shell = Make();
        await shell.Loading;
        SignIn(shell);
        Assert.False(shell.ShowsGuestBanner);
    }

    // ---- Mode changes ----

    [Fact]
    public async Task SigningInKeepsTheStacksAndReloadsThePages()
    {
        ShellViewModel shell = Make();
        shell.Navigation.Select(SidebarSection.Explore);
        shell.Navigation.Push(new Route.Artist("UC1"));
        shell.RequestSignIn();
        int generation = shell.ContentGeneration;

        SignIn(shell);
        await shell.Loading;

        Assert.False(shell.IsSigningIn);
        Assert.True(shell.IsSignedIn);
        Assert.True(shell.ContentGeneration > generation);
        Assert.Equal(SidebarSection.Explore, shell.Navigation.Selection);
        Assert.Equal([new Route.Artist("UC1")], shell.Navigation.PathFor(SidebarSection.Explore));
        Assert.Equal([null], _accountLoads);
        Assert.Equal(Info.AvatarUrl, shell.AvatarUrl);
    }

    [Fact]
    public async Task SigningOutDropsAccountRoutesAndConnectsAsGuest()
    {
        ShellViewModel shell = Make(signedIn: true);
        await shell.Loading;
        shell.Navigation.Push(new Route.Artist("UC1"));
        shell.Navigation.Push(new Route.History());
        shell.IsAccountPresented = true;
        int generation = shell.ContentGeneration;

        await shell.SignOutAsync();
        await shell.Loading;

        Assert.False(shell.IsSignedIn);
        Assert.False(shell.IsAccountPresented);
        Assert.True(shell.ContentGeneration > generation);
        Assert.Equal([new Route.Artist("UC1")], shell.Navigation.PathFor(SidebarSection.Home));
        Assert.Null(shell.AvatarUrl);
        Assert.Equal(1, _connects);
    }

    [Fact]
    public async Task SigningOutLeavesTheLibraryAndChangingTheChannelDoesNot()
    {
        ShellViewModel shell = Make(signedIn: true);
        await shell.Loading;
        shell.Navigation.Select(SidebarSection.Library);
        shell.SelectIdentity(Brand);
        Assert.Equal(SidebarSection.Library, shell.Navigation.Selection);

        await shell.SignOutAsync();
        Assert.Equal(SidebarSection.Home, shell.Navigation.Selection);
    }

    [Fact]
    public async Task SelectingAChannelReloadsAsThatChannel()
    {
        ShellViewModel shell = Make(signedIn: true);
        await shell.Loading;
        shell.IsAccountPresented = true;
        int generation = shell.ContentGeneration;

        shell.SelectIdentity(Brand);
        await shell.Loading;

        Assert.False(shell.IsAccountPresented);
        Assert.Equal(generation + 1, shell.ContentGeneration);
        Assert.Equal([null, "123"], _accountLoads);
        Assert.Equal("123", shell.ActivePageId);

        shell.SelectIdentity(Personal);
        Assert.Null(shell.ActivePageId);
    }

    [Fact]
    public async Task ALostChannelFallsBackToThePersonalProfile()
    {
        ShellViewModel shell = Make(signedIn: true);
        shell.SelectIdentity(Brand);
        await shell.Loading;
        _switcher = new AccountSwitcher([Personal], IsComplete: true);

        shell.RetryAccount();
        await shell.Loading;

        Assert.Equal("Test Channel", shell.Account.LostChannel);
        Assert.Null(shell.ActivePageId);
        Assert.Null(_accountLoads[^1]);
        Assert.IsType<AccountState.Loaded>(shell.Account.State);
    }

    // ---- Sign-in entry points ----

    [Fact]
    public async Task AnExpiredSessionAsksToSignInAgain()
    {
        _fetch = () => throw new RemoteException(RemoteFailure.Unauthorized);
        ShellViewModel shell = Make(signedIn: true);
        await shell.Loading;
        Assert.False(shell.IsSignedIn);
        Assert.True(shell.Session.IsSessionExpired);
        Assert.True(shell.IsSigningIn);
    }

    [Fact]
    public async Task AClosedSignInDialogClearsTheWebSession()
    {
        ShellViewModel shell = Make();
        shell.RequestSignIn();
        Assert.True(shell.IsSigningIn);
        await shell.EndSignInAsync();
        Assert.False(shell.IsSigningIn);
        Assert.Equal(1, _cleaner.Count);
    }

    [Fact]
    public async Task ACompletedSignInIsNotCleared()
    {
        ShellViewModel shell = Make();
        shell.RequestSignIn();
        SignIn(shell);
        await shell.EndSignInAsync();
        Assert.True(shell.IsSignedIn);
        Assert.Equal(0, _cleaner.Count);
    }

    /// <summary>The dialog would share the web profile that is being wiped.</summary>
    [Fact]
    public async Task SignInWaitsForTheWipe()
    {
        TaskCompletionSource wipe = new();
        ShellViewModel shell = Make();
        shell.RequestSignIn();
        _cleaner.Clear = () => wipe.Task;
        Task end = shell.EndSignInAsync();
        Assert.False(shell.CanSignIn);
        shell.RequestSignIn();
        Assert.False(shell.IsSigningIn);

        wipe.SetResult();
        await end;
        Assert.True(shell.CanSignIn);
        shell.RequestSignIn();
        Assert.True(shell.IsSigningIn);
    }

    [Fact]
    public async Task ASignedInUserIsNotAskedToSignIn()
    {
        ShellViewModel shell = Make();
        SignIn(shell);
        await shell.Loading;
        shell.RequestSignIn();
        Assert.False(shell.IsSigningIn);
    }

    // ---- Sign-out errors ----

    [Fact]
    public async Task ASessionThatCannotBeDeletedShowsTheError()
    {
        ShellViewModel shell = Make(signedIn: true);
        _store.FailsToDelete = true;
        await shell.SignOutAsync();
        Assert.True(shell.IsSignedIn);
        Assert.True(shell.HasSignOutError);

        _store.FailsToDelete = false;
        await shell.SignOutAsync();
        Assert.False(shell.HasSignOutError);
    }

    [Fact]
    public async Task AFailedWipeShowsTheError()
    {
        ShellViewModel shell = Make(signedIn: true);
        _cleaner.Clear = () => throw new InvalidOperationException();
        await shell.SignOutAsync();
        Assert.True(shell.IsSignedIn);
        Assert.True(shell.HasSignOutError);

        _cleaner.Clear = () => Task.CompletedTask;
        await shell.SignOutAsync();
        Assert.False(shell.HasSignOutError);
        Assert.False(shell.IsSignedIn);
    }

    // ---- Store unavailable ----

    [Fact]
    public async Task AnUnavailableStoreLoadsNothingUntilTheUserDecides()
    {
        _store.FailsToRead = true;
        ShellViewModel shell = Make();
        await shell.Loading;
        Assert.True(shell.IsStoreUnavailable);
        Assert.Equal(0, _connects);

        shell.Session.ContinueAsGuest();
        await shell.Loading;
        Assert.False(shell.IsStoreUnavailable);
        Assert.Equal(1, _connects);
    }

    // ---- Navigation state ----

    [Fact]
    public void TheNavigationStateIsSavedAsItChanges()
    {
        ShellViewModel shell = Make();
        Assert.Null(_preferences.NavigationState);
        shell.Navigation.Select(SidebarSection.Explore);
        shell.Navigation.Push(new Route.Artist("UC1"));

        NavigationModel restored = NavigationModel.Restored(_preferences.NavigationState, isSignedIn: false);
        Assert.Equal(SidebarSection.Explore, restored.Selection);
        Assert.Equal([new Route.Artist("UC1")], restored.PathFor(SidebarSection.Explore));
    }

    [Fact]
    public async Task HistoryOpensFromTheAccountFlyout()
    {
        ShellViewModel shell = Make(signedIn: true);
        await shell.Loading;
        shell.IsAccountPresented = true;
        shell.OpenHistory();
        Assert.False(shell.IsAccountPresented);
        Assert.Equal([new Route.History()], shell.Navigation.PathFor(SidebarSection.Home));
    }

    [Fact]
    public async Task ADisposedShellIgnoresTheSession()
    {
        ShellViewModel shell = Make();
        await shell.Loading;
        shell.Dispose();
        int generation = shell.ContentGeneration;
        SignIn(shell);
        Assert.Equal(generation, shell.ContentGeneration);
        Assert.Empty(_accountLoads);
    }

    // ---- Pages ----

    [Fact]
    public void AGuestBrowsesOnceConnected()
    {
        TaskCompletionSource connecting = new();
        _connect = () => connecting.Task;
        ShellViewModel shell = Make();
        Assert.False(shell.Browse.Home.IsReady);
        connecting.SetResult();
        Assert.True(SpinWait.SpinUntil(() => shell.Browse.Home.IsReady, TimeSpan.FromSeconds(3)));
    }

    [Fact]
    public void AnAccountBrowsesAtOnceOnPagesOfItsOwn()
    {
        _connect = () => new TaskCompletionSource().Task;
        ShellViewModel shell = Make();
        BrowseViewModel guestHome = shell.Browse.Home;
        BrowseViewModel? shown = null;
        shell.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ShellViewModel.ContentGeneration))
            {
                shown = shell.Browse.Home;
            }
        };
        SignIn(shell);
        Assert.True(shell.Browse.Home.IsReady);
        Assert.NotSame(guestHome, shell.Browse.Home);
        Assert.Same(shell.Browse.Home, shown);
        Assert.False(guestHome.IsReady);
    }
}
