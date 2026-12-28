using System.Globalization;
using System.Text;
using RutaWave.Music.SharedKernel;

namespace RutaWave.Music.Lyrics;

/// <summary>
/// Reads enhanced LRC (<c>[mm:ss.xx]</c> line tags, <c>&lt;mm:ss.xx&gt;</c> word tags). No production source feeds it yet.
/// </summary>
public static class EnhancedLRCParser
{
    private static readonly char[] NewlineChars = ['\r', '\n', '\v', '\f', '\u0085', '\u2028', '\u2029'];

    // shortcut: several leading line tags (`[t1][t2]text`) are not expanded, add it if a source needs it.
    public static TimedLyrics? Parse(string text)
    {
        List<(double Start, string Body)> rows = [];
        foreach (string raw in text.Split(NewlineChars, StringSplitOptions.RemoveEmptyEntries))
        {
            string line = raw.Trim();
            if (!line.StartsWith('[') || line.IndexOf(']') is not (int close and > 0))
            {
                continue;
            }

            if (TryParseTime(line.AsSpan(1, close - 1), out double start))
            {
                rows.Add((start, line[(close + 1)..]));
            }
        }

        List<(double Start, string Body)> sorted = [.. rows.OrderBy(static row => row.Start)];
        List<TimedLyrics.Line> lines = [];
        bool measured = true;

        for (int index = 0; index < sorted.Count; index++)
        {
            (double start, string body) = sorted[index];
            double? next = index + 1 < sorted.Count ? sorted[index + 1].Start : null;
            List<Segment> parsed = Segments(body);
            string plain = string.Concat(parsed.Select(static s => s.Text)).Trim();
            if (plain.Length == 0)
            {
                continue;
            }

            if (!parsed.Any(static s => s.Start is not null))
            {
                measured = false;
                lines.Add(WordTiming.CreateLine(plain, start, next));
                continue;
            }

            lines.Add(TimedLine(parsed, start, next));
        }

        return lines.Count == 0
            ? null
            : new TimedLyrics(
                new EquatableList<TimedLyrics.Line>(lines),
                Source: null,
                Timing: measured ? TimedLyrics.TimingKind.Measured : TimedLyrics.TimingKind.Estimated);
    }

    /// <summary>Splits a body at <c>&lt;time&gt;</c> tags. Text before the first tag has no start; a malformed tag joins the text before it.</summary>
    private static List<Segment> Segments(string body)
    {
        List<Segment> result = [new(null, new StringBuilder())];
        ReadOnlySpan<char> rest = body.AsSpan();
        while (true)
        {
            int open = rest.IndexOf('<');
            if (open < 0)
            {
                break;
            }

            result[^1].Text.Append(rest[..open]);
            ReadOnlySpan<char> afterOpen = rest[(open + 1)..];
            int closeOffset = afterOpen.IndexOf('>');
            if (closeOffset < 0)
            {
                rest = rest[open..];
                break;
            }

            if (TryParseTime(afterOpen[..closeOffset], out double start))
            {
                result.Add(new Segment(start, new StringBuilder()));
            }

            rest = afterOpen[(closeOffset + 1)..];
        }

        result[^1].Text.Append(rest);
        return result;
    }

    private static TimedLyrics.Line TimedLine(List<Segment> parsed, double start, double? next)
    {
        List<TimedLyrics.Word> words = [];
        for (int index = 0; index < parsed.Count; index++)
        {
            Segment segment = parsed[index];
            string token = segment.Text.ToString().Trim();
            double? wordStart = segment.Start ?? (index == 0 ? start : null);
            if (token.Length == 0 || wordStart is not double startValue)
            {
                continue;
            }

            double? nextStart = index + 1 < parsed.Count ? parsed[index + 1].Start : null;
            double wordEnd = nextStart ?? next ?? startValue;
            words.Add(new TimedLyrics.Word(token, startValue, Math.Max(wordEnd, startValue)));
        }

        string text = string.Join(' ', words.Select(static w => w.Text));
        double? lineEnd = words.Count > 0 ? words[^1].End : null;
        return new TimedLyrics.Line(text, start, lineEnd, new EquatableList<TimedLyrics.Word>(words));
    }

    private static bool TryParseTime(ReadOnlySpan<char> tag, out double time)
    {
        time = 0;
        int colon = tag.IndexOf(':');
        if (colon < 0)
        {
            return false;
        }

        ReadOnlySpan<char> minutesSpan = tag[..colon];
        ReadOnlySpan<char> rest = tag[(colon + 1)..];
        if (rest.IndexOf(':') >= 0
            || minutesSpan.Length > 4
            || !int.TryParse(minutesSpan, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int minutes)
            || minutes < 0)
        {
            return false;
        }

        int dot = rest.IndexOf('.');
        ReadOnlySpan<char> wholeSpan = dot < 0 ? rest : rest[..dot];
        if (!int.TryParse(wholeSpan, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int whole)
            || whole is < 0 or >= 60)
        {
            return false;
        }

        double fraction = 0;
        if (dot >= 0)
        {
            ReadOnlySpan<char> fracSpan = rest[(dot + 1)..];
            if (fracSpan.IndexOf('.') >= 0 || fracSpan.Length is not (2 or 3))
            {
                return false;
            }

            foreach (char c in fracSpan)
            {
                if (!char.IsAsciiDigit(c))
                {
                    return false;
                }
            }

            if (!int.TryParse(fracSpan, NumberStyles.None, CultureInfo.InvariantCulture, out int digits))
            {
                return false;
            }

            fraction = digits / (fracSpan.Length == 2 ? 100.0 : 1000.0);
        }

        time = minutes * 60 + whole + fraction;
        return true;
    }

    private sealed record Segment(double? Start, StringBuilder Text);
}
