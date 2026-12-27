using Xunit;

namespace RutaWave.PlayerEngine.Tests;

public class CleanupNameTests
{
    [Theory]
    [InlineData("Radiohead - Topic", "Radiohead")]
    [InlineData("Rihanna VEVO", "Rihanna")]
    [InlineData("RIHANNAVEVO", "RIHANNA")]
    [InlineData("Song (Official Video)", "Song")]
    [InlineData("Song [Official Video]", "Song")]
    [InlineData("Song (Lyrics)", "Song")]
    [InlineData("Song (Lyric Video)", "Song")]
    [InlineData("Song (Visualizer)", "Song")]
    [InlineData("Song (Audio)", "Song")]
    [InlineData("Song (Performance Video)", "Song")]
    [InlineData("Song (Clip Official)", "Song")]
    [InlineData("Song (Video Version)", "Song")]
    [InlineData("Song (HD)", "Song")]
    [InlineData("Song (HQ Audio)", "Song")]
    [InlineData("Song (Live)", "Song")]
    [InlineData("Song (4K Upgrade)", "Song")]
    [InlineData("Song (4K)", "Song")]
    [InlineData("Song (official lyrics) more", "Song more")]
    [InlineData("Plain Title", "Plain Title")]
    [InlineData("", "")]
    public void Cleans(string input, string expected)
    {
        Assert.Equal(expected, SongInfoParser.CleanupName(input));
    }

    [Fact]
    public void ReplacesFirstMatchOnly()
    {
        Assert.Equal("A B (Official Audio)", SongInfoParser.CleanupName("A (Official Video) B (Official Audio)"));
    }

    [Theory]
    [InlineData("Song (Live) remix")]
    [InlineData("Song (HD) remix")]
    [InlineData("Song (4K) remix")]
    public void AnchoredPatternsIgnoreMidString(string input)
    {
        Assert.Equal(input, SongInfoParser.CleanupName(input));
    }
}
