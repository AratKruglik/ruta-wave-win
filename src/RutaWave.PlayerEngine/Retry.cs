namespace RutaWave.PlayerEngine;

public static class Retry
{
    /// <summary>Runs <paramref name="attempt"/> at once, then up to <paramref name="retries"/> more times, until it returns true.</summary>
    public static async Task<bool> UntilSuccessAsync(Func<Task<bool>> attempt, int retries, TimeSpan delay)
    {
        ArgumentNullException.ThrowIfNull(attempt);
        // No ConfigureAwait(false): the attempts have to stay on the caller's UI thread.
        while (!await attempt())
        {
            if (retries-- <= 0)
            {
                return false;
            }

            await Task.Delay(delay);
        }

        return true;
    }
}
