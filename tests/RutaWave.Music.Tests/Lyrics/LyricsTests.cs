using RutaWave.Music.Lyrics;
using RutaWave.Music.SharedKernel;
using Xunit;

namespace RutaWave.Music.Tests.Lyrics;

public class LyricsTests
{
    private const string Enhanced = """
        [ar:Placeholder]
        [00:10.00]<00:10.00>one <00:10.50>two <00:11.20>three<00:12.00>
        [00:13.00]<00:13.00>four <00:13.40>five
        """;

    [Fact]
    public void LineIndexFindsTheLastStartedLine()
    {
        TimedLyrics lyrics = new(
            new EquatableList<TimedLyrics.Line>([new TimedLyrics.Line("a", 1), new TimedLyrics.Line("b", 3)]),
            Source: null);
        Assert.Null(new TimedLyrics(default, Source: null).LineIndexAt(5));
        Assert.Null(lyrics.LineIndexAt(0.5));
        Assert.Equal(0, lyrics.LineIndexAt(1));
        Assert.Equal(0, lyrics.LineIndexAt(2.9));
        Assert.Equal(1, lyrics.LineIndexAt(3));
        Assert.Equal(1, lyrics.LineIndexAt(99));
    }

    [Fact]
    public void EstimatesWordsByLength()
    {
        var words = WordTiming.Estimate("a bb cccc", start: 10, end: 14);
        Assert.Equal(["a", "bb", "cccc"], words.Select(w => w.Text));
        double[] cuts = [10, 10 + 4.0 / 7, 10 + 12.0 / 7, 14];
        Assert.Equal(cuts[..^1], words.Select(w => w.Start));
        Assert.Equal(cuts[1..], words.Select(w => w.End));
    }

    [Fact]
    public void EstimateEdges()
    {
        Assert.Empty(WordTiming.Estimate("", start: 0, end: 5));
        Assert.Equal(["a", "b"], WordTiming.Estimate("  a   b  ", start: 0, end: 2).Select(w => w.Text));
        Assert.Equal(new EquatableList<TimedLyrics.Word>([new TimedLyrics.Word("solo", 1, 3)]), WordTiming.Estimate("solo", start: 1, end: 3));
        Assert.Equal(["hi,", "you!"], WordTiming.Estimate("hi, you!", start: 0, end: 1).Select(w => w.Text));
    }

    [Fact]
    public void EstimatesWordsByGraphemeClusterCount()
    {
        var words = WordTiming.Estimate("🎵 a", start: 0, end: 2);
        Assert.Equal(["🎵", "a"], words.Select(w => w.Text));
        Assert.Equal([0.0, 1.0], words.Select(w => w.Start));
        Assert.Equal([1.0, 2.0], words.Select(w => w.End));
    }

    [Fact]
    public void PositionLookup()
    {
        TimedLyrics.Line first = new("a b", 10, 14, WordTiming.Estimate("a b", 10, 14));
        TimedLyrics.Line second = new("plain", 20);
        TimedLyrics lyrics = new(new EquatableList<TimedLyrics.Line>([first, second]), Source: null);
        Assert.Null(lyrics.PositionAt(9));
        Assert.Equal(new TimedLyrics.Position(0, 0), lyrics.PositionAt(10));
        Assert.Equal(new TimedLyrics.Position(0, 1), lyrics.PositionAt(12));
        Assert.Equal(new TimedLyrics.Position(0, null), lyrics.PositionAt(16));
        Assert.Equal(new TimedLyrics.Position(1, null), lyrics.PositionAt(20));
        Assert.Equal(new TimedLyrics.Position(1, null), lyrics.PositionAt(99));
    }

    [Fact]
    public void WordProgressIsClamped()
    {
        TimedLyrics.Word word = new("a", 2, 4);
        Assert.Equal(0, word.ProgressAt(1));
        Assert.Equal(0.5, word.ProgressAt(3));
        Assert.Equal(1, word.ProgressAt(9));
        Assert.Equal(1, new TimedLyrics.Word("a", 2, 2).ProgressAt(2));
    }

    [Fact]
    public void EnhancedLRCGivesMeasuredWords()
    {
        TimedLyrics? lyrics = EnhancedLRCParser.Parse(Enhanced);
        Assert.NotNull(lyrics);
        Assert.Equal(TimedLyrics.TimingKind.Measured, lyrics.Timing);
        Assert.Equal(2, lyrics.Lines.Count);
        Assert.Equal(["one", "two", "three"], lyrics.Lines[0].Words.Select(w => w.Text));
        Assert.Equal([10, 10.5, 11.2], lyrics.Lines[0].Words.Select(w => w.Start));
        Assert.Equal(12, lyrics.Lines[0].End);
        Assert.Equal(13.4, lyrics.Lines[1].Words[^1].End);
    }

    [Fact]
    public void EnhancedLRCMeetsTheDriftTarget()
    {
        TimedLyrics? lyrics = EnhancedLRCParser.Parse(Enhanced);
        Assert.NotNull(lyrics);
        var words = lyrics.Lines[0].Words;
        Assert.Equal(new TimedLyrics.Position(0, 0), lyrics.PositionAt(words[0].Start + 0.149));
        Assert.Equal(new TimedLyrics.Position(0, 1), lyrics.PositionAt(words[1].Start));
    }

    [Fact]
    public void EnhancedLRCWithoutWordTagsIsEstimated()
    {
        TimedLyrics? lyrics = EnhancedLRCParser.Parse("[00:01.00]a b\n[00:03.00]<bad>c d\n[x]skip\n[00:05.00]  ");
        Assert.NotNull(lyrics);
        Assert.Equal(TimedLyrics.TimingKind.Estimated, lyrics.Timing);
        Assert.Equal(["a b", "c d"], lyrics.Lines.Select(l => l.Text));
        Assert.Equal([1, 2], lyrics.Lines[0].Words.Select(w => w.Start));
        Assert.Null(EnhancedLRCParser.Parse(""));
        Assert.Null(EnhancedLRCParser.Parse("[ar:x]"));
    }

    [Fact]
    public void EnhancedLRCSplitsOnEveryUnicodeNewline()
    {
        TimedLyrics? lyrics = EnhancedLRCParser.Parse(
            "[00:01.00]a\v[00:02.00]b\f[00:03.00]c\u0085[00:04.00]d\u2028[00:05.00]e\u2029[00:06.00]f\r\n[00:07.00]g");
        Assert.NotNull(lyrics);
        Assert.Equal(["a", "b", "c", "d", "e", "f", "g"], lyrics.Lines.Select(l => l.Text));
    }

    [Fact]
    public void EnhancedLRCReadsASignedTagTheWaySwiftIntDoes()
    {
        TimedLyrics? lyrics = EnhancedLRCParser.Parse("[+1:02.00]plus\n[-0:+3.00]zero\n[-1:02.00]minus\n[ 1:02.00]space");
        Assert.NotNull(lyrics);
        Assert.Equal(["zero", "plus"], lyrics.Lines.Select(l => l.Text));
        Assert.Equal([3, 62], lyrics.Lines.Select(l => l.Start));
    }

    [Fact]
    public void PositionAtLineEndAndAfterLastLineEnd()
    {
        TimedLyrics.Line line = new("a b", 10, 14, WordTiming.Estimate("a b", 10, 14));
        TimedLyrics lyrics = new(new EquatableList<TimedLyrics.Line>([line]), Source: null);
        Assert.Equal(new TimedLyrics.Position(0, 1), lyrics.PositionAt(13.999));
        Assert.Equal(new TimedLyrics.Position(0, null), lyrics.PositionAt(14));
        Assert.Equal(new TimedLyrics.Position(0, null), lyrics.PositionAt(500));
    }

    [Fact]
    public void EnhancedLRCSortsRowsAndReadsThreeDigitFractions()
    {
        TimedLyrics? lyrics = EnhancedLRCParser.Parse("[01:05.000]<01:05.000>late\n[01:02.250]<01:02.250>early <01:02.750>bird");
        Assert.NotNull(lyrics);
        Assert.Equal(["early bird", "late"], lyrics.Lines.Select(l => l.Text));
        Assert.Equal([62.25, 62.75], lyrics.Lines[0].Words.Select(w => w.Start));
        Assert.Equal(65, lyrics.Lines[0].Words[1].End);
    }

    [Fact]
    public void EnhancedLRCIgnoresInvalidLineTags()
    {
        Assert.Null(EnhancedLRCParser.Parse(
            "[00:5.5]a\n[00:60.00]b\n[-1:00.00]c\n[00:01.00.00]d\n[999999999999999999:00.00]e\n[00:01.-5]f"));
    }

    [Fact]
    public void EnhancedLRCKeepsLeadingTextAndDropsMalformedWordTags()
    {
        TimedLyrics? lead = EnhancedLRCParser.Parse("[00:01.00]lead <00:02.00>tail");
        Assert.NotNull(lead);
        Assert.Equal(["lead", "tail"], lead.Lines[0].Words.Select(w => w.Text));
        Assert.Equal([1, 2], lead.Lines[0].Words.Select(w => w.Start));

        TimedLyrics? bad = EnhancedLRCParser.Parse("[00:01.00]<00:01.00>a <zz>b <00:02.00>c");
        Assert.NotNull(bad);
        Assert.Equal("a b c", bad.Lines[0].Text);
        Assert.Equal(["a b", "c"], bad.Lines[0].Words.Select(w => w.Text));
    }

    [Fact]
    public void EnhancedLRCMixedLinesAreEstimated()
    {
        TimedLyrics? lyrics = EnhancedLRCParser.Parse("[00:01.00]<00:01.00>a <00:01.50>b\n[00:03.00]c d");
        Assert.NotNull(lyrics);
        Assert.Equal(TimedLyrics.TimingKind.Estimated, lyrics.Timing);
        Assert.Equal([1, 1.5], lyrics.Lines[0].Words.Select(w => w.Start));
        Assert.Empty(lyrics.Lines[1].Words);
    }
}
