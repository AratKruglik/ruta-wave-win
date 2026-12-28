using System.Globalization;
using RutaWave.Music.SharedKernel;

namespace RutaWave.Music.Lyrics;

/// <summary>Spreads a line's duration over its words, weighted by character count.</summary>
public static class WordTiming
{
    public static EquatableList<TimedLyrics.Word> Estimate(string text, double start, double end)
    {
        string[] tokens = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        int[] lengths = new int[tokens.Length];
        int total = 0;
        for (int i = 0; i < tokens.Length; i++)
        {
            int length = new StringInfo(tokens[i]).LengthInTextElements;
            lengths[i] = length;
            total += length;
        }

        if (total == 0)
        {
            return default;
        }

        List<TimedLyrics.Word> words = new(tokens.Length);
        int consumed = 0;
        for (int i = 0; i < tokens.Length; i++)
        {
            string token = tokens[i];
            double wordStart = start + (end - start) * consumed / total;
            consumed += lengths[i];
            double wordEnd = i == tokens.Length - 1 ? end : start + (end - start) * consumed / total;
            words.Add(new TimedLyrics.Word(token, wordStart, wordEnd));
        }

        return new EquatableList<TimedLyrics.Word>(words);
    }

    /// <summary>A line whose end is unknown or not after its start stays line-only.</summary>
    public static TimedLyrics.Line CreateLine(string text, double start, double? end)
    {
        if (end is not double endValue || endValue <= start)
        {
            return new TimedLyrics.Line(text, start, end);
        }

        return new TimedLyrics.Line(text, start, endValue, Estimate(text, start, endValue));
    }
}
