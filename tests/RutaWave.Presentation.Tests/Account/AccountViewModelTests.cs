using RutaWave.Auth;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Account;
using Xunit;

namespace RutaWave.Presentation.Tests.Account;

/// <summary>Ported from macOS <c>AccountModelTests.swift</c>; the cases after the divider are Windows only.</summary>
public sealed class AccountViewModelTests
{
    private static readonly IReadOnlyList<SessionCookie> Cookies = [Fakes.Cookie("SAPISID")];
    private static readonly AccountInfo Info = new("Ann", "@ann", null);
    private static readonly SelectedChannel Channel = new("123", "Test Channel");
    private static readonly AccountIdentity Personal = new("Ann", null, null);
    private static readonly AccountIdentity Brand = new("Test Channel", null, "123");

    private static Task<AccountSwitcher> Listed(params AccountIdentity[] identities) =>
        Task.FromResult(new AccountSwitcher([.. identities], IsComplete: true));

    private static Task<AccountSwitcher> Incomplete(params AccountIdentity[] identities) =>
        Task.FromResult(new AccountSwitcher([.. identities], IsComplete: false));

    private static bool Keep()
    {
        Assert.Fail("must keep the channel");
        return true;
    }

    private static Task<bool> StillSignedIn(IReadOnlyList<SessionCookie> cookies) => Task.FromResult(true);

    [Fact]
    public async Task UnauthorizedExpiresTheSession()
    {
        AccountViewModel model = new((_, _) => Listed(), (_, _, _) => throw new RemoteException(RemoteFailure.Unauthorized));
        List<IReadOnlyList<SessionCookie>> expired = [];
        await model.LoadAsync(Cookies, null, () => true, cookies =>
        {
            expired.Add(cookies);
            return Task.FromResult(false);
        }, TestContext.Current.CancellationToken);
        Assert.Equal([Cookies], expired);
        Assert.IsType<AccountState.Loading>(model.State);
    }

    [Fact]
    public async Task UnauthorizedKeptSessionFails()
    {
        AccountViewModel model = new((_, _) => Listed(), (_, _, _) => throw new RemoteException(RemoteFailure.Unauthorized));
        await model.LoadAsync(Cookies, null, () => true, StillSignedIn, TestContext.Current.CancellationToken);
        Assert.IsType<AccountState.Failed>(model.State);
    }

    [Fact]
    public async Task OtherErrorFailsWithoutExpiring()
    {
        AccountViewModel model = new((_, _) => Listed(), (_, _, _) => throw new InvalidOperationException());
        int expireCalls = 0;
        await model.LoadAsync(Cookies, null, () => true, _ =>
        {
            expireCalls++;
            return Task.FromResult(true);
        }, TestContext.Current.CancellationToken);
        Assert.Equal(0, expireCalls);
        Assert.IsType<AccountState.Failed>(model.State);
    }

    [Fact]
    public async Task SuccessLoadsInfo()
    {
        AccountViewModel model = new((_, _) => Listed(), (_, _, _) => Task.FromResult(Info));
        await model.LoadAsync(Cookies, null, () => true, _ =>
        {
            Assert.Fail("must not expire");
            return Task.FromResult(true);
        }, TestContext.Current.CancellationToken);
        Assert.Equal(Info, Assert.IsType<AccountState.Loaded>(model.State).Info);
    }

    [Fact]
    public async Task AChannelStillInTheAccountLoadsAsThatChannel()
    {
        List<string?> asked = [];
        AccountViewModel model = new((_, _) => Listed(Personal, Brand), Asking(asked));
        await model.LoadAsync(Cookies, Channel, Keep, StillSignedIn, TestContext.Current.CancellationToken);
        Assert.Equal(["123"], asked);
        Assert.Equal([Personal, Brand], model.Identities);
        Assert.Null(model.LostChannel);
    }

    [Fact]
    public async Task AChannelGoneFromTheAccountFallsBackAndIsReported()
    {
        int lost = 0;
        List<string?> asked = [];
        AccountViewModel model = new((_, _) => Listed(Personal), Asking(asked));
        await model.LoadAsync(Cookies, Channel, () =>
        {
            lost++;
            return true;
        }, StillSignedIn, TestContext.Current.CancellationToken);
        Assert.Equal(1, lost);
        Assert.Empty(asked);
        Assert.Equal("Test Channel", model.LostChannel);
    }

    [Fact]
    public async Task AModelThatDoesNotListNeverDropsTheChannel()
    {
        List<string?> asked = [];
        AccountViewModel model = new(null, Asking(asked));
        await model.LoadAsync(Cookies, Channel, Keep, StillSignedIn, TestContext.Current.CancellationToken);
        Assert.Equal(["123"], asked);
        Assert.Empty(model.Identities);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AListThatFailsOrComesBackEmptyKeepsTheChannel(bool throwsError)
    {
        List<string?> asked = [];
        AccountViewModel model = new((_, _) => throwsError ? throw new InvalidOperationException() : Listed(), Asking(asked));
        await model.LoadAsync(Cookies, Channel, Keep, StillSignedIn, TestContext.Current.CancellationToken);
        Assert.Equal(["123"], asked);
        Assert.IsType<AccountState.Loaded>(model.State);
    }

    [Fact]
    public async Task AnIncompleteListWithoutTheChannelKeepsIt()
    {
        List<string?> asked = [];
        AccountViewModel model = new((_, _) => Incomplete(Personal), Asking(asked));
        await model.LoadAsync(Cookies, Channel, Keep, StillSignedIn, TestContext.Current.CancellationToken);
        Assert.Equal(["123"], asked);
        Assert.Null(model.LostChannel);
    }

    [Fact]
    public async Task AChannelPickedWhileTheListLoadedIsNotDropped()
    {
        AccountViewModel model = new((_, _) => Listed(Personal), (_, _, _) => Task.FromResult(Info));
        // The session already holds another channel, so the loss of the old one is not applied or reported.
        await model.LoadAsync(Cookies, Channel, () => false, StillSignedIn, TestContext.Current.CancellationToken);
        Assert.Null(model.LostChannel);
    }

    [Fact]
    public async Task AnUnconfirmedChannelWhoseMenuFailsIsKept()
    {
        // An unreadable menu may be a format change, not a removed channel.
        AccountViewModel model = new((_, _) => Incomplete(Personal), (_, _, _) => throw new RemoteException(RemoteFailure.Failed));
        await model.LoadAsync(Cookies, Channel, Keep, StillSignedIn, TestContext.Current.CancellationToken);
        Assert.IsType<AccountState.Failed>(model.State);
    }

    [Fact]
    public async Task AFailedListKeepsTheChannelEvenIfTheMenuFails()
    {
        AccountViewModel model = new((_, _) => throw new InvalidOperationException(), (_, _, _) => throw new RemoteException(RemoteFailure.Failed));
        await model.LoadAsync(Cookies, Channel, Keep, StillSignedIn, TestContext.Current.CancellationToken);
        Assert.IsType<AccountState.Failed>(model.State);
    }

    [Fact]
    public async Task AnEmptyListKeepsTheChannelEvenIfTheMenuFails()
    {
        AccountViewModel model = new((_, _) => Listed(), (_, _, _) => throw new RemoteException(RemoteFailure.Failed));
        await model.LoadAsync(Cookies, Channel, Keep, StillSignedIn, TestContext.Current.CancellationToken);
        Assert.IsType<AccountState.Failed>(model.State);
    }

    [Fact]
    public async Task AFailedListClearsChannelsFromAnEarlierLoad()
    {
        bool fails = false;
        AccountViewModel model = new(
            (_, _) => fails ? throw new InvalidOperationException() : Listed(Personal, Brand),
            (_, _, _) => Task.FromResult(Info));
        await model.LoadAsync(Cookies, null, Keep, StillSignedIn, TestContext.Current.CancellationToken);
        Assert.Equal([Personal, Brand], model.Identities);
        fails = true;
        await model.LoadAsync(Cookies, null, Keep, StillSignedIn, TestContext.Current.CancellationToken);
        Assert.Empty(model.Identities);
    }

    [Fact]
    public async Task AConfirmedChannelWhoseMenuFailsIsKept()
    {
        AccountViewModel model = new((_, _) => Listed(Personal, Brand), (_, _, _) => throw new RemoteException(RemoteFailure.Failed));
        await model.LoadAsync(Cookies, Channel, Keep, StillSignedIn, TestContext.Current.CancellationToken);
        Assert.IsType<AccountState.Failed>(model.State);
    }

    [Fact]
    public async Task TheSettingsModelNeverDropsTheChannelOnAFailedMenu()
    {
        AccountViewModel model = new(null, (_, _, _) => throw new RemoteException(RemoteFailure.Failed));
        await model.LoadAsync(Cookies, Channel, Keep, StillSignedIn, TestContext.Current.CancellationToken);
        Assert.IsType<AccountState.Failed>(model.State);
    }

    // ---- Windows only ----

    [Fact]
    public async Task ACancelledLoadLeavesTheNewerStateAlone()
    {
        TaskCompletionSource<AccountInfo> slow = new();
        AccountViewModel model = new(null, (_, pageId, _) => pageId is null ? Task.FromResult(Info) : slow.Task);
        using CancellationTokenSource first = new();
        Task stale = model.LoadAsync(Cookies, Channel, Keep, StillSignedIn, first.Token);
        await first.CancelAsync();
        await model.LoadAsync(Cookies, null, Keep, StillSignedIn, TestContext.Current.CancellationToken);

        slow.SetResult(new AccountInfo("Stale", null, null));
        await stale;

        Assert.Equal(Info, Assert.IsType<AccountState.Loaded>(model.State).Info);
    }

    [Fact]
    public async Task ACancelledCallThatThrowsDoesNotFailTheModel()
    {
        AccountViewModel model = new(null, async (_, _, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return Info;
        });
        using CancellationTokenSource source = new();
        Task load = model.LoadAsync(Cookies, null, Keep, StillSignedIn, source.Token);
        await source.CancelAsync();
        await load;
        Assert.IsType<AccountState.Loading>(model.State);
    }

    [Fact]
    public async Task RowsAppearOnlyWhenThereIsAChannelToSwitchTo()
    {
        AccountViewModel alone = new((_, _) => Listed(Personal), (_, _, _) => Task.FromResult(Info));
        await alone.LoadAsync(Cookies, null, Keep, StillSignedIn, TestContext.Current.CancellationToken);
        Assert.Empty(alone.Rows(null, "Personal profile"));

        AccountViewModel both = new((_, _) => Listed(Personal, Brand), (_, _, _) => Task.FromResult(Info));
        await both.LoadAsync(Cookies, null, Keep, StillSignedIn, TestContext.Current.CancellationToken);
        Assert.Equal([Personal, Brand], both.Rows(null, "Personal profile"));
    }

    [Fact]
    public void AnActiveChannelAlwaysHasAWayBackToThePersonalProfile()
    {
        AccountViewModel model = new(null, (_, _, _) => Task.FromResult(Info));
        Assert.Equal([new AccountIdentity("Personal profile", null, null)], model.Rows("123", "Personal profile"));
    }

    private static Func<IReadOnlyList<SessionCookie>, string?, CancellationToken, Task<AccountInfo>> Asking(List<string?> asked) =>
        (_, pageId, _) =>
        {
            asked.Add(pageId);
            return Task.FromResult(Info);
        };
}
