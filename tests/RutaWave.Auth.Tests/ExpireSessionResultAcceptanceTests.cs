using RutaWave.Music.SharedKernel;
using Xunit;

namespace RutaWave.Auth.Tests;

public class ExpireSessionResultAcceptanceTests
{
    private static (AuthSession Session, EquatableList<SessionCookie> Cookies) SignedInSession(
        SessionStoreSpy store,
        IWebSessionCleaner cleaner)
    {
        store.Stored = SessionCookies.Encode(
            SessionCookies.RequiredNames.Select(name => new SessionCookie(name, "v", ".youtube.com")).ToList());
        AuthSession session = new(store, cleaner, new InMemoryChannelStore());
        AuthState.SignedIn signedIn = Assert.IsType<AuthState.SignedIn>(session.State);
        return (session, signedIn.Cookies);
    }

    /// <summary>AC-14: both callers learn the session is over, and it is ended once.</summary>
    [Fact]
    public async Task TwoOverlapping401sEndTheSessionOnceAndBothSaySo()
    {
        TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        SessionStoreSpy store = new();
        WebSessionCleanerSpy cleaner = new(onClear: _ => gate.Task);
        (AuthSession session, EquatableList<SessionCookie> cookies) = SignedInSession(store, cleaner);

        Task<bool> first = session.ExpireSessionAsync(cookies, TestContext.Current.CancellationToken);
        Task<bool> second = session.ExpireSessionAsync(cookies, TestContext.Current.CancellationToken);
        gate.SetResult();

        bool[] results = await Task.WhenAll(first, second);
        Assert.Equal([true, true], results);
        Assert.True(session.IsSessionExpired);
        Assert.Equal(1, store.DeleteCount);
    }

    /// <summary>AC-15</summary>
    [Fact]
    public async Task AFailedStoreDeleteReportsThatTheSessionDidNotEnd()
    {
        SessionStoreSpy store = new();
        (AuthSession session, EquatableList<SessionCookie> cookies) = SignedInSession(store, new WebSessionCleanerSpy());
        store.DeleteError = new SessionStoreException("unavailable");

        bool ended = await session.ExpireSessionAsync(cookies, TestContext.Current.CancellationToken);

        Assert.False(ended);
        Assert.True(session.State.IsSignedIn);
        Assert.False(session.IsSessionExpired);
    }
}
