using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using RutaWave.Music.SharedKernel;

namespace RutaWave.Auth;

/// <summary>
/// Session state machine used on the UI thread (matches macOS <c>@MainActor @Observable AuthSession</c>).
/// </summary>
public sealed class AuthSession : ObservableObject, ISessionProvider
{
    public const string ChannelKey = "selectedChannel";

    private readonly ISessionStore _store;
    private readonly IWebSessionCleaner _webSessionCleaner;
    private readonly ISelectedChannelStore _channelStore;
    private readonly TimeProvider _timeProvider;
    private readonly SynchronizationContext? _syncContext;

    private AuthState _state = new AuthState.SignedOut();
    private Exception? _signInError;
    private SessionStoreException? _signOutError;
    private bool _isSigningOut;
    private bool _isSessionExpired;
    private SelectedChannel? _channel;

    public AuthSession(
        ISessionStore store,
        IWebSessionCleaner webSessionCleaner,
        ISelectedChannelStore channelStore,
        TimeProvider? timeProvider = null)
    {
        _store = store;
        _webSessionCleaner = webSessionCleaner;
        _channelStore = channelStore;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _syncContext = SynchronizationContext.Current;

        _channel = LoadStoredChannel(channelStore);
        Restore();
    }

    public AuthState State
    {
        get => _state;
        private set
        {
            if (SetProperty(ref _state, value))
            {
                OnPropertyChanged(nameof(Identity));
            }
        }
    }

    public Exception? SignInError
    {
        get => _signInError;
        private set => SetProperty(ref _signInError, value);
    }

    public SessionStoreException? SignOutError
    {
        get => _signOutError;
        private set => SetProperty(ref _signOutError, value);
    }

    public bool IsSigningOut
    {
        get => _isSigningOut;
        private set => SetProperty(ref _isSigningOut, value);
    }

    public bool IsSessionExpired
    {
        get => _isSessionExpired;
        private set => SetProperty(ref _isSessionExpired, value);
    }

    /// <summary>
    /// <see langword="null"/> is the personal profile.
    /// </summary>
    public SelectedChannel? Channel
    {
        get => _channel;
        private set
        {
            if (SetProperty(ref _channel, value))
            {
                OnPropertyChanged(nameof(Identity));
            }
        }
    }

    public SessionIdentity Identity =>
        !State.IsSignedIn
            ? new SessionIdentity.Guest()
            : Channel is { } channel
                ? new SessionIdentity.Channel(channel.PageId)
                : new SessionIdentity.Personal();

    /// <summary>
    /// A channel with an invalid page id is ignored rather than turned into the personal profile.
    /// </summary>
    public void SelectChannel(SelectedChannel? channel)
    {
        if (channel is not null && !SelectedChannel.IsValid(channel.PageId))
        {
            return;
        }

        Channel = channel;
        if (channel is not null)
        {
            string json = JsonSerializer.Serialize(channel, AuthJsonContext.Default.SelectedChannel);
            _channelStore.Write(json);
        }
        else
        {
            _channelStore.Delete();
        }
    }

    public void Restore()
    {
        byte[]? data;
        try
        {
            data = _store.Read();
        }
        catch (SessionStoreException ex)
        {
            State = new AuthState.StoreUnavailable(ex);
            return;
        }

        switch (SessionCookies.Restore(data, _timeProvider.GetUtcNow()))
        {
            case SessionCookies.RestoreOutcome.SignedIn signedIn:
                State = new AuthState.SignedIn(signedIn.Cookies);
                break;
            case SessionCookies.RestoreOutcome.SignedOut:
            case SessionCookies.RestoreOutcome.Corrupt:
                if (data is not null)
                {
                    try
                    {
                        _store.Delete();
                    }
                    catch (SessionStoreException)
                    {
                    }
                }

                State = new AuthState.SignedOut();
                SelectChannel(null);
                break;
        }
    }

    public void ClearSignInError() => SignInError = null;

    public void ContinueAsGuest()
    {
        if (State is not AuthState.StoreUnavailable)
        {
            return;
        }

        State = new AuthState.SignedOut();
        SelectChannel(null);
    }

    // The state guard matters: a successful sign-in dismisses the dialog, which must not wipe the new session.
    public async Task CancelSignInAsync(CancellationToken cancellationToken = default)
    {
        if (State is not AuthState.SignedOut || IsSigningOut)
        {
            return;
        }

        SignInError = null;
        IsSigningOut = true;
        try
        {
            await _webSessionCleaner.ClearAsync(cancellationToken);
        }
        finally
        {
            IsSigningOut = false;
        }
    }

    public async Task SignOutAsync(CancellationToken cancellationToken = default)
    {
        if (IsSigningOut)
        {
            return;
        }

        IsSigningOut = true;
        try
        {
            SignOutError = null;
            // Web data first: a crash mid-wipe must not leave an empty session store next to live google.com cookies.
            await _webSessionCleaner.ClearAsync(cancellationToken);
            try
            {
                _store.Delete();
            }
            catch (SessionStoreException ex)
            {
                SignOutError = ex;
                return;
            }

            State = new AuthState.SignedOut();
            SelectChannel(null);
        }
        finally
        {
            IsSigningOut = false;
        }
    }

    // The caller passes the cookies it sent, so a late 401 from a replaced session is ignored.
    public Task<bool> ExpireSessionAsync(IReadOnlyList<SessionCookie> cookies, CancellationToken cancellationToken = default)
    {
        if (_syncContext is not null && SynchronizationContext.Current != _syncContext)
        {
            TaskCompletionSource<bool> tcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
            _syncContext.Post(async _ =>
            {
                try
                {
                    tcs.SetResult(await ExpireSessionCoreAsync(cookies, cancellationToken));
                }
                catch (OperationCanceledException ex)
                {
                    tcs.SetCanceled(ex.CancellationToken);
                }
                catch (Exception ex)
                {
                    tcs.SetException(ex);
                }
            }, null);
            return tcs.Task;
        }

        return ExpireSessionCoreAsync(cookies, cancellationToken);
    }

    private async Task<bool> ExpireSessionCoreAsync(IReadOnlyList<SessionCookie> cookies, CancellationToken cancellationToken)
    {
        if (IsSigningOut || State is not AuthState.SignedIn current || !current.Cookies.SequenceEqual(cookies))
        {
            return true;
        }

        await SignOutAsync(cancellationToken);
        if (State is not AuthState.SignedOut)
        {
            return false;
        }

        IsSessionExpired = true;
        return true;
    }

    // Returns false while the cookie set is still incomplete, so the caller keeps observing.
    public bool CompleteSignIn(IReadOnlyList<SessionCookie> cookies)
    {
        if (State is not AuthState.SignedOut || IsSigningOut)
        {
            return false;
        }

        try
        {
            byte[] data = SessionCookies.Encode(cookies);
            if (SessionCookies.Restore(data, _timeProvider.GetUtcNow()) is not SessionCookies.RestoreOutcome.SignedIn restored)
            {
                return false;
            }

            _store.Write(data);
            // A sign-in may be another Google account, so it never inherits a channel chosen before it.
            SelectChannel(null);
            State = new AuthState.SignedIn(restored.Cookies);
            IsSessionExpired = false;
            SignInError = null;
        }
        catch (Exception ex) when (ex is SessionStoreException or JsonException)
        {
            SignInError = ex;
        }

        return true;
    }

    public Task<Credentials?> CurrentCredentialsAsync(CancellationToken cancellationToken = default)
    {
        if (_syncContext is not null && SynchronizationContext.Current != _syncContext)
        {
            TaskCompletionSource<Credentials?> tcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
            _syncContext.Post(_ =>
            {
                try
                {
                    tcs.SetResult(CurrentCredentialsCore());
                }
                catch (Exception ex)
                {
                    tcs.SetException(ex);
                }
            }, null);
            return tcs.Task;
        }

        return Task.FromResult(CurrentCredentialsCore());
    }

    private Credentials? CurrentCredentialsCore() =>
        State is AuthState.SignedIn signedIn
            ? new Credentials(signedIn.Cookies, Channel?.PageId)
            : null;

    /// <summary>
    /// A guest session for UI-test fixtures: no session store access and no write to persisted settings.
    /// </summary>
    public static AuthSession CreateFixtureGuest(TimeProvider? timeProvider = null) =>
        new(new EmptySessionStore(), new NoOpWebSessionCleaner(), new InMemoryChannelStore(), timeProvider);

    private static SelectedChannel? LoadStoredChannel(ISelectedChannelStore channelStore)
    {
        string? json = channelStore.Read();
        if (string.IsNullOrEmpty(json))
        {
            return null;
        }

        try
        {
            SelectedChannel? channel = JsonSerializer.Deserialize(json, AuthJsonContext.Default.SelectedChannel);
            return channel is not null && SelectedChannel.IsValid(channel.PageId) ? channel : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed class EmptySessionStore : ISessionStore
    {
        public byte[]? Read() => null;

        public void Write(byte[] data)
        {
        }

        public void Delete()
        {
        }
    }

    private sealed class NoOpWebSessionCleaner : IWebSessionCleaner
    {
        public Task ClearAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class InMemoryChannelStore : ISelectedChannelStore
    {
        private string? _value;

        public string? Read() => _value;

        public void Write(string value) => _value = value;

        public void Delete() => _value = null;
    }
}
