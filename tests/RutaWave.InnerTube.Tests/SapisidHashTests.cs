using Xunit;

namespace RutaWave.InnerTube.Tests;

public class SapisidHashTests
{
    // printf '%s' '1700000000 test-sapisid-value https://music.youtube.com' | shasum -a 1
    [Fact]
    public void MatchesIndependentlyComputedVector()
    {
        string hash = SapisidHash.Make("test-sapisid-value", 1_700_000_000, "https://music.youtube.com");
        Assert.Equal("1700000000_0c0d2e2ebe5f3603ce622ae1dceaa2917419aeb8", hash);
    }

    [Fact]
    public void HasExpectedFormat()
    {
        string hash = SapisidHash.Make("x", 42, "https://music.youtube.com");
        Assert.Matches(@"^\d+_[0-9a-f]{40}$", hash);
    }
}
