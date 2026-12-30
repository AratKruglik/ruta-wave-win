using Xunit;

namespace RutaWave.PlayerEngine.Tests;

public class RetryAcceptanceTests
{
    [Fact]
    public async Task Ac1_AFailedAttemptFollowedByASuccessfulOneSucceeds()
    {
        int attempts = 0;

        bool succeeded = await Retry.UntilSuccessAsync(
            () => Task.FromResult(++attempts == 2),
            PlayerRules.MaxReloadAttempts,
            TimeSpan.Zero);

        Assert.True(succeeded);
        Assert.Equal(2, attempts);
    }

    [Fact]
    public async Task Ac2_AttemptsStopAtTheLimitAndReportFailureOnce()
    {
        int attempts = 0;

        bool succeeded = await Retry.UntilSuccessAsync(
            () =>
            {
                attempts++;
                return Task.FromResult(false);
            },
            PlayerRules.MaxReloadAttempts,
            TimeSpan.Zero);

        Assert.False(succeeded);
        Assert.Equal(3, attempts);
    }

    [Fact]
    public async Task Ac3_NothingIsCreatedOnceTheHostIsClosedDuringThePause()
    {
        bool closed = false;
        int creations = 0;

        // Like the host: a closed one has nothing left to do, so its attempt reports success.
        Task<bool> Attempt()
        {
            if (closed)
            {
                return Task.FromResult(true);
            }

            creations++;
            closed = true;
            return Task.FromResult(false);
        }

        bool finished = await Retry.UntilSuccessAsync(Attempt, PlayerRules.MaxReloadAttempts, TimeSpan.Zero);

        Assert.True(finished);
        Assert.Equal(1, creations);
    }
}
