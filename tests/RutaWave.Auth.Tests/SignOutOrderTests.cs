using Xunit;

namespace RutaWave.Auth.Tests;

public class SignOutOrderTests
{
    // The host closes the account player inside this notification, before the shared profile is wiped.
    [Fact]
    public async Task SigningOutIsAnnouncedBeforeTheWebDataIsCleared()
    {
        List<string> events = [];
        SessionStoreSpy store = new() { Stored = AuthTestHelpers.ValidSessionData() };
        AuthSession session = new(store, new WebSessionCleanerSpy(events), new InMemoryChannelStore());
        session.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(AuthSession.IsSigningOut) && session.IsSigningOut)
            {
                events.Add("signing-out");
            }
        };

        await session.SignOutAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["signing-out", "web.clear"], events);
    }
}
