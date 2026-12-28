using System.Collections.Concurrent;
using System.Runtime.ExceptionServices;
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

    [Fact]
    public async Task SignOutAsyncResumesOnCapturedSynchronizationContext()
    {
        using SingleThreadedContext syncContext = new();
        int cleanerCompletionThreadId = -1;
        WebSessionCleanerSpy cleaner = new(onClear: ct =>
        {
            TaskCompletionSource gate = new();
            _ = Task.Run(() =>
            {
                cleanerCompletionThreadId = Environment.CurrentManagedThreadId;
                gate.SetResult();
            }, ct);
            return gate.Task;
        });

        List<(string? PropertyName, int ThreadId, SynchronizationContext? Context)> notifications = [];
        int afterAwaitThreadId = -1;
        SynchronizationContext? afterAwaitContext = null;

        await syncContext.InvokeAsync(async () =>
        {
            SessionStoreSpy store = new();
            (AuthSession session, _) = SignedInSession(store, cleaner);
            session.SelectChannel(new SelectedChannel("1", "Test Channel"));
            session.PropertyChanged += (_, e) =>
                notifications.Add((e.PropertyName, Environment.CurrentManagedThreadId, SynchronizationContext.Current));

            await session.SignOutAsync(TestContext.Current.CancellationToken);
            afterAwaitThreadId = Environment.CurrentManagedThreadId;
            afterAwaitContext = SynchronizationContext.Current;
        });

        Assert.NotEqual(syncContext.ThreadId, cleanerCompletionThreadId);
        Assert.Equal(syncContext.ThreadId, afterAwaitThreadId);
        Assert.Same(syncContext, afterAwaitContext);
        Assert.Contains(notifications, n => n.PropertyName == nameof(AuthSession.State));
        Assert.Contains(notifications, n => n.PropertyName == nameof(AuthSession.IsSigningOut));
        Assert.Contains(notifications, n => n.PropertyName == nameof(AuthSession.Channel));
        Assert.All(notifications, n =>
        {
            Assert.Equal(syncContext.ThreadId, n.ThreadId);
            Assert.Same(syncContext, n.Context);
        });
    }

    [Fact]
    public async Task CancelSignInAsyncResumesOnCapturedSynchronizationContext()
    {
        using SingleThreadedContext syncContext = new();
        int cleanerCompletionThreadId = -1;
        WebSessionCleanerSpy cleaner = new(onClear: ct =>
        {
            TaskCompletionSource gate = new();
            _ = Task.Run(() =>
            {
                cleanerCompletionThreadId = Environment.CurrentManagedThreadId;
                gate.SetResult();
            }, ct);
            return gate.Task;
        });

        List<(string? PropertyName, int ThreadId, SynchronizationContext? Context)> notifications = [];
        int afterAwaitThreadId = -1;
        SynchronizationContext? afterAwaitContext = null;

        await syncContext.InvokeAsync(async () =>
        {
            AuthSession session = CreateSession(new SessionStoreSpy(), cleaner);
            session.PropertyChanged += (_, e) =>
                notifications.Add((e.PropertyName, Environment.CurrentManagedThreadId, SynchronizationContext.Current));

            await session.CancelSignInAsync(TestContext.Current.CancellationToken);
            afterAwaitThreadId = Environment.CurrentManagedThreadId;
            afterAwaitContext = SynchronizationContext.Current;
        });

        Assert.NotEqual(syncContext.ThreadId, cleanerCompletionThreadId);
        Assert.Equal(syncContext.ThreadId, afterAwaitThreadId);
        Assert.Same(syncContext, afterAwaitContext);
        Assert.Equal(2, notifications.Count(n => n.PropertyName == nameof(AuthSession.IsSigningOut)));
        Assert.All(notifications, n =>
        {
            Assert.Equal(syncContext.ThreadId, n.ThreadId);
            Assert.Same(syncContext, n.Context);
        });
    }

    [Fact]
    public async Task ExpireSessionAsyncMarshalsOntoCapturedSynchronizationContext()
    {
        using SingleThreadedContext syncContext = new();
        int cleanerStartThreadId = -1;
        SynchronizationContext? cleanerStartContext = null;
        int cleanerCompletionThreadId = -1;
        WebSessionCleanerSpy cleaner = new(onClear: ct =>
        {
            cleanerStartThreadId = Environment.CurrentManagedThreadId;
            cleanerStartContext = SynchronizationContext.Current;
            TaskCompletionSource gate = new();
            _ = Task.Run(() =>
            {
                cleanerCompletionThreadId = Environment.CurrentManagedThreadId;
                gate.SetResult();
            }, ct);
            return gate.Task;
        });

        List<(string? PropertyName, int ThreadId, SynchronizationContext? Context)> notifications = [];
        (AuthSession session, EquatableList<SessionCookie> cookies) = await syncContext.InvokeAsync(() =>
        {
            SessionStoreSpy store = new();
            (AuthSession created, EquatableList<SessionCookie> sessionCookies) = SignedInSession(store, cleaner);
            created.SelectChannel(new SelectedChannel("1", "Test Channel"));
            created.PropertyChanged += (_, e) =>
                notifications.Add((e.PropertyName, Environment.CurrentManagedThreadId, SynchronizationContext.Current));
            return (created, sessionCookies);
        });

        int callerThreadId = -1;
        bool expired = await Task.Run(() =>
        {
            callerThreadId = Environment.CurrentManagedThreadId;
            return session.ExpireSessionAsync(cookies, TestContext.Current.CancellationToken);
        }, TestContext.Current.CancellationToken);

        Assert.NotEqual(syncContext.ThreadId, callerThreadId);
        Assert.Equal(syncContext.ThreadId, cleanerStartThreadId);
        Assert.Same(syncContext, cleanerStartContext);
        Assert.NotEqual(syncContext.ThreadId, cleanerCompletionThreadId);
        Assert.True(expired);
        Assert.IsType<AuthState.SignedOut>(session.State);
        Assert.True(session.IsSessionExpired);
        Assert.Contains(notifications, n => n.PropertyName == nameof(AuthSession.IsSigningOut));
        Assert.Contains(notifications, n => n.PropertyName == nameof(AuthSession.State));
        Assert.Contains(notifications, n => n.PropertyName == nameof(AuthSession.Channel));
        Assert.Contains(notifications, n => n.PropertyName == nameof(AuthSession.IsSessionExpired));
        Assert.All(notifications, n =>
        {
            Assert.Equal(syncContext.ThreadId, n.ThreadId);
            Assert.Same(syncContext, n.Context);
        });
    }

    [Fact]
    public async Task CurrentCredentialsAsyncMarshalsOntoCapturedSynchronizationContext()
    {
        using SingleThreadedContext syncContext = new();
        (AuthSession session, EquatableList<SessionCookie> cookies) = await syncContext.InvokeAsync(() =>
        {
            SessionStoreSpy store = new();
            (AuthSession created, EquatableList<SessionCookie> sessionCookies) = SignedInSession(store);
            created.SelectChannel(new SelectedChannel("123456789012345678901", "Test Channel"));
            return (created, sessionCookies);
        });

        int postsBefore = syncContext.PostCount;
        int callerThreadId = -1;
        Credentials? credentials = await Task.Run(() =>
        {
            callerThreadId = Environment.CurrentManagedThreadId;
            return session.CurrentCredentialsAsync(TestContext.Current.CancellationToken);
        }, TestContext.Current.CancellationToken);

        Assert.NotEqual(syncContext.ThreadId, callerThreadId);
        Assert.Equal(postsBefore + 1, syncContext.PostCount);
        Assert.NotNull(credentials);
        Assert.Equal(cookies, credentials.Cookies);
        Assert.Equal("123456789012345678901", credentials.PageId);
    }

    private sealed class SingleThreadedContext : SynchronizationContext, IDisposable
    {
        private readonly BlockingCollection<(SendOrPostCallback Callback, object? State)> _queue = new();
        private readonly Thread _thread;
        private int _postCount;

        public SingleThreadedContext()
        {
            _thread = new Thread(RunLoop) { IsBackground = true, Name = "AuthSessionTests.SyncContext" };
            _thread.Start();
        }

        public int ThreadId => _thread.ManagedThreadId;

        public int PostCount => Volatile.Read(ref _postCount);

        public override void Post(SendOrPostCallback d, object? state)
        {
            Interlocked.Increment(ref _postCount);
            _queue.Add((d, state));
        }

        public override void Send(SendOrPostCallback d, object? state)
        {
            if (Environment.CurrentManagedThreadId == _thread.ManagedThreadId)
            {
                d(state);
                return;
            }

            Exception? captured = null;
            using ManualResetEventSlim done = new();
            _queue.Add((_ =>
            {
                try
                {
                    d(state);
                }
                catch (Exception ex)
                {
                    captured = ex;
                }
                finally
                {
                    done.Set();
                }
            }, null));
            done.Wait();
            if (captured is not null)
            {
                ExceptionDispatchInfo.Capture(captured).Throw();
            }
        }

        public Task InvokeAsync(Func<Task> action)
        {
            TaskCompletionSource tcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Post(async _ =>
            {
                try
                {
                    await action();
                    tcs.SetResult();
                }
                catch (Exception ex)
                {
                    tcs.SetException(ex);
                }
            }, null);
            return tcs.Task;
        }

        public Task<T> InvokeAsync<T>(Func<T> func)
        {
            TaskCompletionSource<T> tcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Post(_ =>
            {
                try
                {
                    tcs.SetResult(func());
                }
                catch (Exception ex)
                {
                    tcs.SetException(ex);
                }
            }, null);
            return tcs.Task;
        }

        public void Dispose()
        {
            _queue.CompleteAdding();
            if (Environment.CurrentManagedThreadId != _thread.ManagedThreadId)
            {
                _thread.Join();
            }

            _queue.Dispose();
        }

        private void RunLoop()
        {
            SetSynchronizationContext(this);
            foreach ((SendOrPostCallback callback, object? state) in _queue.GetConsumingEnumerable())
            {
                callback(state);
            }
        }
    }
}
