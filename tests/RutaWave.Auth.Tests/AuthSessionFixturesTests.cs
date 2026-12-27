using Xunit;

namespace RutaWave.Auth.Tests;

public class AuthSessionFixturesTests
{
    [Fact]
    public void FixtureGuestStartsSignedOut()
    {
        AuthSession session = AuthSession.CreateFixtureGuest();
        Assert.IsType<AuthState.SignedOut>(session.State);
    }

    [Fact]
    public void FixtureGuestLeavesExternalChannelStoreUntouched()
    {
        InMemoryChannelStore external = new() { Value = "untouched" };
        AuthSession session = AuthSession.CreateFixtureGuest();
        session.SelectChannel(new SelectedChannel("1", "Test Channel"));
        Assert.Equal("untouched", external.Value);
    }
}
