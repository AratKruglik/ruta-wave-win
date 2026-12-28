using System.Text;
using RutaWave.InnerTube.Tests.Support;
using RutaWave.Music.Lyrics;
using Xunit;

namespace RutaWave.InnerTube.Tests;

public sealed class TimedLyricsParserTests
{
    private static byte[] Answer((string Text, string? Start)[] lines, string?[]? ends = null)
    {
        IEnumerable<string> rows = lines.Select((line, index) =>
        {
            string end = ends is not null && index < ends.Length && ends[index] is string endValue
                ? $",\"endTimeMilliseconds\":\"{endValue}\""
                : string.Empty;
            string cue = line.Start is string startValue
                ? $",\"cueRange\":{{\"startTimeMilliseconds\":\"{startValue}\"{end}}}"
                : string.Empty;
            return $"{{\"lyricLine\":\"{line.Text}\"{cue}}}";
        });
        string model = $"{{\"timedLyricsModel\":{{\"lyricsData\":{{\"timedLyricsData\":[{string.Join(",", rows)}],\"sourceMessage\":\"Source: Test\"}}}}}}";
        return Encoding.UTF8.GetBytes($"{{\"contents\":{{\"elementRenderer\":{{\"newElement\":{{\"type\":{{\"componentType\":{{\"model\":{model}}}}}}}}}}}}}");
    }

    [Fact]
    public void TimedFixtureGivesAscendingLines()
    {
        TimedLyrics? lyrics = TimedLyricsParser.Parse(Fixture.Data("timed-lyrics"));
        Assert.NotNull(lyrics);
        Assert.Equal(8, lyrics.Lines.Count);
        Assert.Equal("Placeholder line 1", lyrics.Lines[0].Text);
        Assert.Equal(0.17, lyrics.Lines[0].Start);
        Assert.Equal(7.12, lyrics.Lines[0].End);
        Assert.NotEmpty(lyrics.Lines[0].Words);
        Assert.Equal(TimedLyrics.TimingKind.Estimated, lyrics.Timing);
        double[] starts = lyrics.Lines.Select(l => l.Start).ToArray();
        Assert.Equal(starts.Order(), starts);
        Assert.Equal("Source: Musixmatch", lyrics.Source);
    }

    [Fact]
    public void LinesWithoutTimesAreNil()
    {
        Assert.Null(TimedLyricsParser.Parse(Fixture.Data("timed-lyrics-untimed")));
    }

    [Fact]
    public void MessageIsNil()
    {
        Assert.Null(TimedLyricsParser.Parse(Fixture.Data("timed-lyrics-none")));
    }

    [Fact]
    public void UnknownShapeIsUnexpected()
    {
        InnerTubeException ex1 = Assert.Throws<InnerTubeException>(() => TimedLyricsParser.Parse("{\"contents\":{}}"u8));
        Assert.Equal(InnerTubeErrorKind.UnexpectedResponse, ex1.Kind);

        InnerTubeException ex2 = Assert.Throws<InnerTubeException>(() => TimedLyricsParser.Parse("nope"u8));
        Assert.Equal(InnerTubeErrorKind.UnexpectedResponse, ex2.Kind);
    }

    [Fact]
    public void NonNumericStartIsUnexpected()
    {
        InnerTubeException ex = Assert.Throws<InnerTubeException>(() => TimedLyricsParser.Parse(Answer([("a", "soon")])));
        Assert.Equal(InnerTubeErrorKind.UnexpectedResponse, ex.Kind);

        foreach (string start in new[] { "nan", "1e3", "-1" })
        {
            InnerTubeException bad = Assert.Throws<InnerTubeException>(() => TimedLyricsParser.Parse(Answer([("a", start)])));
            Assert.Equal(InnerTubeErrorKind.UnexpectedResponse, bad.Kind);
        }
    }

    [Fact]
    public void ZeroLinesIsNil()
    {
        Assert.Null(TimedLyricsParser.Parse(Answer([])));
    }

    [Fact]
    public void BlankLinesAreDroppedAndOrderIsSorted()
    {
        TimedLyrics? lyrics = TimedLyricsParser.Parse(Answer([("b", "2000"), ("  ", "1500"), ("a", "1000")]));
        Assert.NotNull(lyrics);
        Assert.Equal(["a", "b"], lyrics.Lines.Select(l => l.Text));
        Assert.Equal([1.0, 2.0], lyrics.Lines.Select(l => l.Start));
    }

    [Fact]
    public void EndsFallBackToTheNextStart()
    {
        byte[] data = Answer(
            [("a b", "1000"), ("c d", "3000"), ("e f", "5000"), ("g h", "7000")],
            ends: ["1000", "2500", "9000", "soon"]);
        TimedLyrics? lyrics = TimedLyricsParser.Parse(data);
        Assert.NotNull(lyrics);
        var lines = lyrics.Lines;
        Assert.Equal(3.0, lines[0].End);
        Assert.Equal(5.0, lines[1].End);
        Assert.Equal(7.0, lines[2].End);
        Assert.Null(lines[3].End);
        Assert.Empty(lines[3].Words);
    }

    [Fact]
    public void NonStringEndFallsBackToTheNextStart()
    {
        string json = Encoding.UTF8.GetString(Answer([("a b", "1000"), ("c", "3000")], ends: ["2000"]));
        byte[] data = Encoding.UTF8.GetBytes(json.Replace("\"endTimeMilliseconds\":\"2000\"", "\"endTimeMilliseconds\":2000", StringComparison.Ordinal));
        TimedLyrics? lyrics = TimedLyricsParser.Parse(data);
        Assert.NotNull(lyrics);
        var lines = lyrics.Lines;
        Assert.Equal(2, lines.Count);
        Assert.Equal(3.0, lines[0].End);
    }

    [Fact]
    public void LastLineWithoutEndIsLineOnly()
    {
        TimedLyrics? lyrics = TimedLyricsParser.Parse(Answer([("a", "1000")]));
        Assert.NotNull(lyrics);
        var lines = lyrics.Lines;
        Assert.Null(lines[0].End);
        Assert.Empty(lines[0].Words);
    }

    [Fact]
    public void SameStartLinesLoseTheZeroLengthOneToLineOnly()
    {
        byte[] data = Answer([("a b", "1000"), ("c d", "1000")], ends: ["2000", "3000"]);
        TimedLyrics? lyrics = TimedLyricsParser.Parse(data);
        Assert.NotNull(lyrics);
        var lines = lyrics.Lines;
        Assert.Equal(2, lines.Count);
        Assert.Equal(1, lines.Count(l => l.Words.Count == 0));
    }

    [Fact]
    public void MissingOrNullLyricLineIsUnexpected()
    {
        byte[] missing = Encoding.UTF8.GetBytes(
            "{\"contents\":{\"elementRenderer\":{\"newElement\":{\"type\":{\"componentType\":{\"model\":{\"timedLyricsModel\":{\"lyricsData\":{\"timedLyricsData\":[{\"cueRange\":{\"startTimeMilliseconds\":\"1000\"}}]}}}}}}}}}");
        InnerTubeException exMissing = Assert.Throws<InnerTubeException>(() => TimedLyricsParser.Parse(missing));
        Assert.Equal(InnerTubeErrorKind.UnexpectedResponse, exMissing.Kind);

        byte[] nullLine = Encoding.UTF8.GetBytes(
            "{\"contents\":{\"elementRenderer\":{\"newElement\":{\"type\":{\"componentType\":{\"model\":{\"timedLyricsModel\":{\"lyricsData\":{\"timedLyricsData\":[{\"lyricLine\":null,\"cueRange\":{\"startTimeMilliseconds\":\"1000\"}}]}}}}}}}}}");
        InnerTubeException exNull = Assert.Throws<InnerTubeException>(() => TimedLyricsParser.Parse(nullLine));
        Assert.Equal(InnerTubeErrorKind.UnexpectedResponse, exNull.Kind);
    }

    [Fact]
    public void SupportsLongTimestamps()
    {
        TimedLyrics? lyrics = TimedLyricsParser.Parse(Answer([("a", "3000000000")], ends: ["3000000005"]));
        Assert.NotNull(lyrics);
        TimedLyrics.Line line = Assert.Single(lyrics.Lines);
        Assert.Equal(3_000_000.0, line.Start);
        Assert.Equal(3_000_000.005, line.End);
    }
}
