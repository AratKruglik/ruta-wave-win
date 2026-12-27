using RutaWave.Music.SharedKernel;

namespace RutaWave.Music.Lyrics;

/// <summary>Lines sorted by <see cref="Line.Start"/>.</summary>
public sealed record TimedLyrics(
    EquatableList<TimedLyrics.Line> Lines,
    string? Source,
    TimedLyrics.TimingKind Timing = TimedLyrics.TimingKind.Estimated)
{
    public enum TimingKind
    {
        Measured,
        Estimated,
    }

    public sealed record Word(string Text, double Start, double End)
    {
        /// <summary>0...1 share of the word sung at <paramref name="time"/>; 1 once a zero-length word is reached.</summary>
        public double ProgressAt(double time)
        {
            if (time < Start)
            {
                return 0;
            }

            if (End <= Start)
            {
                return 1;
            }

            return Math.Min((time - Start) / (End - Start), 1);
        }
    }

    public sealed record Line(
        string Text,
        double Start,
        /// <summary><see langword="null"/> is an unknown end (line-only highlight).</summary>
        double? End = null,
        /// <summary>Empty is a line-only highlight.</summary>
        EquatableList<Word> Words = default);

    public sealed record Position(
        int LineIndex,
        /// <summary><see langword="null"/> when the line has no words, or <c>time</c> is past the line's end (all sung).</summary>
        int? WordIndex);

    /// <summary>The last line that started at or before <paramref name="time"/>. <see langword="null"/> before the first line.</summary>
    public int? LineIndexAt(double time)
    {
        int low = 0;
        int high = Lines.Count;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (Lines[middle].Start <= time)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low == 0 ? null : low - 1;
    }

    /// <summary><see langword="null"/> before the first line.</summary>
    public Position? PositionAt(double time)
    {
        if (LineIndexAt(time) is not int lineIndex)
        {
            return null;
        }

        Line current = Lines[lineIndex];
        if (current.Words.Count == 0)
        {
            return new Position(lineIndex, null);
        }

        if (current.End is double end && time >= end)
        {
            return new Position(lineIndex, null);
        }

        int word = 0;
        for (int i = current.Words.Count - 1; i >= 0; i--)
        {
            if (current.Words[i].Start <= time)
            {
                word = i;
                break;
            }
        }

        return new Position(lineIndex, word);
    }
}
