namespace RutaWave.PlayerEngine.Tests;

internal static class HangGuard
{
    /// <summary>Ends a test that waits for an event that never comes. Long, because a busy CI runner can stall a test for seconds.</summary>
    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);
}
