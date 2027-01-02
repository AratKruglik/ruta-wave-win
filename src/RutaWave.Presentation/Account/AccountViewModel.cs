using CommunityToolkit.Mvvm.ComponentModel;
using RutaWave.Auth;
using RutaWave.Music.SharedKernel;

namespace RutaWave.Presentation.Account;

/// <summary>
/// The account and its channels, as the account flyout shows them. Port of the macOS <c>AccountModel</c>; used on the UI thread.
/// </summary>
/// <param name="list"><see langword="null"/> skips the list: identities stay empty and the selected channel is never dropped.</param>
/// <param name="fetch">Loads the account as the given page id, or as the personal profile.</param>
public sealed class AccountViewModel(
    Func<IReadOnlyList<SessionCookie>, CancellationToken, Task<AccountSwitcher>>? list,
    Func<IReadOnlyList<SessionCookie>, string?, CancellationToken, Task<AccountInfo>> fetch) : ObservableObject
{
    public AccountState State
    {
        get;
        private set => SetProperty(ref field, value);
    } = new AccountState.Loading();

    /// <summary>The personal profile and the channels of the account; empty until the list loads.</summary>
    public EquatableList<AccountIdentity> Identities
    {
        get;
        private set => SetProperty(ref field, value);
    }

    /// <summary>The name of a selected channel the account no longer has, until the user has seen the dialog.</summary>
    public string? LostChannel
    {
        get;
        set => SetProperty(ref field, value);
    }

    /// <summary>
    /// The identities to offer; empty when there is nothing to switch to. An active channel always has a way back to the
    /// personal profile, even when the list failed or left it out.
    /// </summary>
    public IReadOnlyList<AccountIdentity> Rows(string? activePageId, string personalProfileName)
    {
        if (activePageId is not null && Identities.All(identity => identity.PageId is not null))
        {
            return [new AccountIdentity(personalProfileName, null, null), .. Identities];
        }

        return Identities.Count > 1 || activePageId is not null ? Identities : [];
    }

    public Task LoadAsync(AuthSession session, CancellationToken cancellationToken = default)
    {
        if (session.State is not AuthState.SignedIn { Cookies: var cookies })
        {
            State = new AccountState.Loading();
            Identities = [];
            return Task.CompletedTask;
        }

        SelectedChannel? channel = session.Channel;
        return LoadAsync(cookies, channel, DropLost, ExpireAsync, cancellationToken);

        // A channel picked while this load ran is not the one it found missing.
        bool DropLost()
        {
            if (session.Channel != channel)
            {
                return false;
            }

            session.SelectChannel(null);
            return true;
        }

        // Ends the session itself, so it must not stop half way because its own sign-out cancelled this load.
        async Task<bool> ExpireAsync(IReadOnlyList<SessionCookie> sent) =>
            !await session.ExpireSessionAsync(sent, CancellationToken.None);
    }

    /// <param name="cookies">The session to load.</param>
    /// <param name="channel">The selected channel, or <see langword="null"/> for the personal profile.</param>
    /// <param name="onChannelLost">Drops the channel; returns whether it was still the selected one.</param>
    /// <param name="expire">Ends the session the cookies belong to; returns whether the user is still signed in afterwards.</param>
    /// <param name="cancellationToken">A cancelled load changes nothing any more.</param>
    public async Task LoadAsync(
        IReadOnlyList<SessionCookie> cookies,
        SelectedChannel? channel,
        Func<bool> onChannelLost,
        Func<IReadOnlyList<SessionCookie>, Task<bool>> expire,
        CancellationToken cancellationToken = default)
    {
        State = new AccountState.Loading();
        AccountSwitcher? listed = await ListAsync(cookies, cancellationToken);
        if (cancellationToken.IsCancellationRequested)
        {
            return;
        }

        Identities = listed?.Identities ?? [];
        // Only a complete list that lacks the channel proves it is gone; a failed, empty or partial one proves nothing.
        if (channel is not null && listed is { IsComplete: true } && listed.Identities.All(identity => identity.PageId != channel.PageId))
        {
            // Never act as the personal profile without telling the user: likes and edits would land there.
            if (onChannelLost())
            {
                LostChannel = channel.Name;
            }

            return;
        }

        AccountState result;
        try
        {
            result = new AccountState.Loaded(await fetch(cookies, channel?.PageId, cancellationToken));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (!cancellationToken.IsCancellationRequested
                && ex.GetRemoteFailure() == RemoteFailure.Unauthorized
                && !await IsStillSignedInAsync(expire, cookies))
            {
                return;
            }

            result = new AccountState.Failed();
        }

        if (!cancellationToken.IsCancellationRequested)
        {
            State = result;
        }
    }

    // An empty list proves as little as a failed one, so both count as no list.
    private async Task<AccountSwitcher?> ListAsync(IReadOnlyList<SessionCookie> cookies, CancellationToken cancellationToken)
    {
        if (list is null)
        {
            return null;
        }

        try
        {
            AccountSwitcher listed = await list(cookies, cancellationToken);
            return listed.Identities.Count == 0 ? null : listed;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return null;
        }
    }

    // The web view may refuse to clear its profile; the session is then still there.
    private static async Task<bool> IsStillSignedInAsync(
        Func<IReadOnlyList<SessionCookie>, Task<bool>> expire, IReadOnlyList<SessionCookie> cookies)
    {
        try
        {
            return await expire(cookies);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return true;
        }
    }
}
