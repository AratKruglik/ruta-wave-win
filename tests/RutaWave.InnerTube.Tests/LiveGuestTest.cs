using Xunit;

namespace RutaWave.InnerTube.Tests;

public class LiveGuestTest
{
    [Fact]
    public async Task ConnectAsGuestFetchesVisitorDataWhenOptedIn()
    {
        if (!string.Equals(Environment.GetEnvironmentVariable("RUTAWAVE_LIVE_TESTS"), "1", StringComparison.Ordinal))
        {
            return;
        }

        GuestVisitor visitor = new();
        using InnerTubeClient client = new(
            session: new Support.StubSession(null),
            guestVisitor: visitor);

        await client.ConnectAsGuestAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(visitor.GetSnapshot().Value);
    }
}
