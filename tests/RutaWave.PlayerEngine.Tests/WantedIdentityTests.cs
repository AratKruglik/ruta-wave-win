using RutaWave.Auth;
using Xunit;

namespace RutaWave.PlayerEngine.Tests;

public class WantedIdentityTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SignedOutPlaysAsGuest(bool isSigningOut)
    {
        SessionIdentity guest = new SessionIdentity.Guest();

        Assert.Equal(guest, PlayerRules.WantedIdentity(new AuthState.SignedOut(), isSigningOut, guest));
    }

    [Fact]
    public void SignedInPlaysAsTheCurrentIdentity()
    {
        AuthState state = new AuthState.SignedIn(default);
        SessionIdentity personal = new SessionIdentity.Personal();
        SessionIdentity channel = new SessionIdentity.Channel("1");

        Assert.Equal(personal, PlayerRules.WantedIdentity(state, isSigningOut: false, personal));
        Assert.Equal(channel, PlayerRules.WantedIdentity(state, isSigningOut: false, channel));
    }

    [Fact]
    public void SigningOutTurnsThePlayerOff()
    {
        Assert.Null(PlayerRules.WantedIdentity(
            new AuthState.SignedIn(default), isSigningOut: true, new SessionIdentity.Personal()));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UnavailableStoreTurnsThePlayerOff(bool isSigningOut)
    {
        AuthState state = new AuthState.StoreUnavailable(new SessionStoreException("unavailable"));

        Assert.Null(PlayerRules.WantedIdentity(state, isSigningOut, new SessionIdentity.Guest()));
    }
}
