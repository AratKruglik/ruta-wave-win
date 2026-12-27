using System.Text;
using System.Text.Json;
using RutaWave.Music.SharedKernel;
using Xunit;

namespace RutaWave.Auth.Tests;

public class AuthSessionTests
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly InMemoryChannelStore _channels = new();
    private readonly WebSessionCleanerSpy _cleaner = new();

    private AuthSession CreateSession(SessionStoreSpy store, WebSessionCleanerSpy? cleaner = null) =>
        new(store, cleaner ?? _cleaner, _channels);

    private (AuthSession Session, EquatableList<SessionCookie> Cookies) SignedInSession(
        SessionStoreSpy store,
        WebSessionCleanerSpy? cleaner = null)
    {
        store.Stored = AuthTestHelpers.ValidSessionData();
        AuthSession session = CreateSession(store, cleaner);
        AuthState.SignedIn signedIn = Assert.IsType<AuthState.SignedIn>(session.State);
        return (session, signedIn.Cookies);
    }

    [Fact]
    public void IsSignedInOnlyForSignedIn()
    {
        Assert.True(new AuthState.SignedIn(default).IsSignedIn);
        Assert.False(new AuthState.SignedOut().IsSignedIn);
        Assert.False(new AuthState.StoreUnavailable(new SessionStoreException("unavailable")).IsSignedIn);
    }

    [Fact]
    public void ContinueAsGuestDoesNotTouchStore()
    {
        SessionStoreSpy store = new() { ReadError = new SessionStoreException("unavailable") };
        AuthSession session = CreateSession(store);
        Assert.IsType<AuthState.StoreUnavailable>(session.State);
        session.ContinueAsGuest();
        Assert.IsType<AuthState.SignedOut>(session.State);
        Assert.Equal(0, store.DeleteCount);
    }

    [Fact]
    public void RestoreDropsCorruptEntry()
    {
        SessionStoreSpy store = new() { Stored = Encoding.UTF8.GetBytes("x") };
        AuthSession session = CreateSession(store);
        Assert.IsType<AuthState.SignedOut>(session.State);
        Assert.Equal(1, store.DeleteCount);
    }

    [Fact]
    public async Task CancelSignInKeepsSignedInSession()
    {
        SessionStoreSpy store = new() { Stored = AuthTestHelpers.ValidSessionData() };
        AuthSession session = CreateSession(store);
        Assert.True(session.State.IsSignedIn);
        await session.CancelSignInAsync(TestContext.Current.CancellationToken);
        Assert.True(session.State.IsSignedIn);
        Assert.Equal(0, store.DeleteCount);
        Assert.Equal(0, _cleaner.ClearCount);
    }

    [Fact]
    public void RestoreWithoutItemIsSignedOut()
    {
        SessionStoreSpy store = new();
        AuthSession session = CreateSession(store);
        Assert.False(session.State.IsSignedIn);
        Assert.Equal(0, store.DeleteCount);
    }

    [Fact]
    public void RestoreValidItemIsSignedIn()
    {
        SessionStoreSpy store = new() { Stored = AuthTestHelpers.ValidSessionData() };
        Assert.True(CreateSession(store).State.IsSignedIn);
    }

    [Fact]
    public void UnavailableStoreKeepsItem()
    {
        SessionStoreSpy store = new()
        {
            Stored = Encoding.UTF8.GetBytes("x"),
            ReadError = new SessionStoreException("unavailable"),
        };
        AuthSession session = CreateSession(store);
        Assert.IsType<AuthState.StoreUnavailable>(session.State);
        Assert.Equal(0, store.DeleteCount);
        Assert.NotNull(store.Stored);
    }

    [Fact]
    public void ContinueAsGuestIgnoredWhenSignedIn()
    {
        SessionStoreSpy store = new() { Stored = AuthTestHelpers.ValidSessionData() };
        AuthSession session = CreateSession(store);
        session.ContinueAsGuest();
        Assert.True(session.State.IsSignedIn);
    }

    [Fact]
    public async Task CancelSignInIgnoredWhenStoreUnavailable()
    {
        SessionStoreSpy store = new() { ReadError = new SessionStoreException("unavailable") };
        AuthSession session = CreateSession(store);
        await session.CancelSignInAsync(TestContext.Current.CancellationToken);
        Assert.IsType<AuthState.StoreUnavailable>(session.State);
        Assert.False(session.IsSigningOut);
    }

    [Fact]
    public void CompleteSignInPersistsAndSignsIn()
    {
        SessionStoreSpy store = new();
        AuthSession session = CreateSession(store);
        Assert.True(session.CompleteSignIn(SessionCookies.RequiredNames.Select(n => AuthTestHelpers.MakeCookie(n)).ToList()));
        Assert.True(session.State.IsSignedIn);
        Assert.NotNull(store.Stored);
    }

    [Fact]
    public void CompleteSignInWithIncompleteCookiesKeepsObserving()
    {
        SessionStoreSpy store = new();
        AuthSession session = CreateSession(store);
        Assert.False(session.CompleteSignIn([AuthTestHelpers.MakeCookie("SID")]));
        Assert.False(session.State.IsSignedIn);
        Assert.Null(store.Stored);
    }

    [Fact]
    public async Task SignedInSessionProvidesItsCookies()
    {
        (AuthSession session, EquatableList<SessionCookie> cookies) = SignedInSession(new SessionStoreSpy());
        Credentials? credentials = await session.CurrentCredentialsAsync(TestContext.Current.CancellationToken);
        Assert.NotNull(credentials);
        Assert.Equal(cookies, credentials.Cookies);
    }

    [Fact]
    public async Task SignedOutAndUnavailableStoreAreGuests()
    {
        AuthSession signedOut = CreateSession(new SessionStoreSpy());
        Assert.Null(await signedOut.CurrentCredentialsAsync(TestContext.Current.CancellationToken));

        SessionStoreSpy store = new() { ReadError = new SessionStoreException("unavailable") };
        AuthSession unavailable = CreateSession(store);
        Assert.Null(await unavailable.CurrentCredentialsAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ASelectedChannelSurvivesARelaunchAndSignsRequests()
    {
        SessionStoreSpy store = new();
        (AuthSession session, _) = SignedInSession(store);
        SelectedChannel channel = new("123456789012345678901", "Test Channel");
        session.SelectChannel(channel);
        Assert.Equal("123456789012345678901", (await session.CurrentCredentialsAsync(TestContext.Current.CancellationToken))?.PageId);

        AuthSession relaunched = CreateSession(store);
        Assert.Equal(channel, relaunched.Channel);
        Assert.Equal("123456789012345678901", (await relaunched.CurrentCredentialsAsync(TestContext.Current.CancellationToken))?.PageId);
    }

    [Fact]
    public void IdentityNamesWhoTheAppActsAs()
    {
        Assert.Equal(new SessionIdentity.Guest(), CreateSession(new SessionStoreSpy()).Identity);
        (AuthSession session, _) = SignedInSession(new SessionStoreSpy());
        Assert.Equal(new SessionIdentity.Personal(), session.Identity);
        session.SelectChannel(new SelectedChannel("1", "Test Channel"));
        Assert.Equal(new SessionIdentity.Channel("1"), session.Identity);
    }

    [Fact]
    public async Task ChoosingThePersonalProfileDropsThePageId()
    {
        SessionStoreSpy store = new();
        (AuthSession session, _) = SignedInSession(store);
        session.SelectChannel(new SelectedChannel("1", "Test Channel"));
        session.SelectChannel(null);
        Assert.Null((await session.CurrentCredentialsAsync(TestContext.Current.CancellationToken))?.PageId);
        Assert.Null(CreateSession(store).Channel);
    }

    [Fact]
    public async Task SigningOutForgetsTheChannel()
    {
        SessionStoreSpy store = new();
        (AuthSession session, _) = SignedInSession(store);
        session.SelectChannel(new SelectedChannel("1", "Test Channel"));
        await session.SignOutAsync(TestContext.Current.CancellationToken);
        Assert.Null(session.Channel);
        Assert.Null(CreateSession(store).Channel);
    }

    [Fact]
    public async Task SigningOutClearsWebDataBeforeDeletingStore()
    {
        List<string> events = [];
        SessionStoreSpy store = new(events);
        WebSessionCleanerSpy cleaner = new(events);
        (AuthSession session, _) = SignedInSession(store, cleaner);

        await session.SignOutAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["web.clear", "store.delete"], events);
    }

    [Fact]
    public async Task AnExpiredSessionForgetsTheChannel()
    {
        SessionStoreSpy store = new();
        (AuthSession session, EquatableList<SessionCookie> cookies) = SignedInSession(store);
        session.SelectChannel(new SelectedChannel("1", "Test Channel"));
        await session.ExpireSessionAsync(cookies, TestContext.Current.CancellationToken);
        Assert.Null(session.Channel);
    }

    [Theory]
    [InlineData("12a")]
    [InlineData("")]
    [InlineData("1\r\nX: y")]
    public void AStoredChannelWithABadPageIdIsIgnored(string pageId)
    {
        _channels.Value = JsonSerializer.Serialize(new SelectedChannel(pageId, "Test Channel"), JsonOptions);
        SessionStoreSpy store = new() { Stored = AuthTestHelpers.ValidSessionData() };
        Assert.Equal(new SessionIdentity.Personal(), CreateSession(store).Identity);
    }

    [Fact]
    public void AFreshSignInStartsOnThePersonalProfile()
    {
        _channels.Value = JsonSerializer.Serialize(new SelectedChannel("1", "Test Channel"), JsonOptions);
        SessionStoreSpy store = new() { ReadError = new SessionStoreException("unavailable") };
        AuthSession session = CreateSession(store);
        session.ContinueAsGuest();
        Assert.Null(session.Channel);
        Assert.True(session.CompleteSignIn(SessionCookies.RequiredNames.Select(n => AuthTestHelpers.MakeCookie(n)).ToList()));
        Assert.Equal(new SessionIdentity.Personal(), session.Identity);
    }

    [Fact]
    public void AChannelLeftWithoutASessionIsForgottenAtLaunch()
    {
        _channels.Value = JsonSerializer.Serialize(new SelectedChannel("1", "Test Channel"), JsonOptions);
        Assert.Null(CreateSession(new SessionStoreSpy()).Channel);
    }

    [Fact]
    public async Task ExpireSessionSignsOutAndFlags()
    {
        SessionStoreSpy store = new();
        (AuthSession session, EquatableList<SessionCookie> cookies) = SignedInSession(store);
        await session.ExpireSessionAsync(cookies, TestContext.Current.CancellationToken);
        Assert.IsType<AuthState.SignedOut>(session.State);
        Assert.True(session.IsSessionExpired);
        Assert.Equal(1, store.DeleteCount);
        await session.ExpireSessionAsync(cookies, TestContext.Current.CancellationToken);
        Assert.Equal(1, store.DeleteCount);
    }

    [Fact]
    public async Task ExpireSessionIgnoresStaleCookies()
    {
        SessionStoreSpy store = new();
        (AuthSession session, _) = SignedInSession(store);
        Assert.True(await session.ExpireSessionAsync([AuthTestHelpers.MakeCookie("SID")], TestContext.Current.CancellationToken));
        Assert.True(session.State.IsSignedIn);
        Assert.False(session.IsSessionExpired);
        Assert.Equal(0, store.DeleteCount);
    }

    [Fact]
    public async Task ExpireSessionIgnoresSameNamesWithDifferentValues()
    {
        SessionStoreSpy store = new();
        (AuthSession session, EquatableList<SessionCookie> current) = SignedInSession(store);
        List<SessionCookie> stale = current
            .Select(cookie => cookie with { Value = cookie.Value + "-old" })
            .ToList();
        await session.ExpireSessionAsync(stale, TestContext.Current.CancellationToken);
        Assert.True(session.State.IsSignedIn);
        Assert.False(session.IsSessionExpired);
        Assert.Equal(0, store.DeleteCount);
    }

    [Fact]
    public async Task ExpireSessionIgnoredWhenSignedOut()
    {
        SessionStoreSpy store = new();
        AuthSession session = CreateSession(store);
        Assert.True(await session.ExpireSessionAsync([], TestContext.Current.CancellationToken));
        Assert.False(session.IsSessionExpired);
        Assert.Equal(0, store.DeleteCount);
    }

    [Fact]
    public async Task ExpireSessionKeepsSessionWhenStoreDeleteFails()
    {
        SessionStoreSpy store = new();
        (AuthSession session, EquatableList<SessionCookie> cookies) = SignedInSession(store);
        store.DeleteError = new SessionStoreException("unavailable");
        await session.ExpireSessionAsync(cookies, TestContext.Current.CancellationToken);
        Assert.True(session.State.IsSignedIn);
        Assert.False(session.IsSessionExpired);
    }

    [Fact]
    public async Task CompleteSignInClearsExpiredFlag()
    {
        SessionStoreSpy store = new();
        (AuthSession session, EquatableList<SessionCookie> cookies) = SignedInSession(store);
        await session.ExpireSessionAsync(cookies, TestContext.Current.CancellationToken);
        Assert.True(session.IsSessionExpired);
        Assert.True(session.CompleteSignIn(SessionCookies.RequiredNames.Select(n => AuthTestHelpers.MakeCookie(n)).ToList()));
        Assert.False(session.IsSessionExpired);
    }

    [Fact]
    public void CompleteSignInDoesNotOverwriteSignedInSession()
    {
        SessionStoreSpy store = new();
        (AuthSession session, EquatableList<SessionCookie> cookies) = SignedInSession(store);
        Assert.False(session.CompleteSignIn(
            SessionCookies.RequiredNames.Select(n => AuthTestHelpers.MakeCookie(n, domain: "music.youtube.com")).ToList()));
        AuthState.SignedIn current = Assert.IsType<AuthState.SignedIn>(session.State);
        Assert.Equal(cookies, current.Cookies);
    }
}
