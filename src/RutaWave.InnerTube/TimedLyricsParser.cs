using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using RutaWave.Music.Lyrics;
using RutaWave.Music.SharedKernel;

namespace RutaWave.InnerTube;

/// <summary>
/// Reads the mobile (<c>ANDROID_MUSIC</c>) lyrics answer through a narrow deserialiser; the rest of the answer is huge and unused.
/// </summary>
internal static partial class TimedLyricsParser
{
    private static ReadOnlySpan<byte> XssiPrefix => ")]}'"u8;

    /// <summary><see langword="null"/> is "no timed lyrics": a message, no lines, or lines without times.</summary>
    internal static TimedLyrics? Parse(ReadOnlySpan<byte> data)
    {
        ReadOnlySpan<byte> payload = data.StartsWith(XssiPrefix)
            ? data[XssiPrefix.Length..]
            : data;

        Response? response;
        try
        {
            response = JsonSerializer.Deserialize(payload, TimedLyricsJsonContext.Default.Response);
        }
        catch (JsonException ex)
        {
            throw InnerTubeException.UnexpectedResponse(ex);
        }

        ResponseModel? model = response?.Contents?.ElementRenderer?.NewElement?.Type?.ComponentType?.Model;
        if (model is null)
        {
            throw InnerTubeException.UnexpectedResponse();
        }

        if (model.MusicMessageModel is not null)
        {
            return null;
        }

        LyricsData? lyricsData = model.TimedLyricsModel?.LyricsData;
        if (lyricsData?.TimedLyricsData is null)
        {
            throw InnerTubeException.UnexpectedResponse();
        }

        List<(string Text, double Start, double? End)> cues = [];
        foreach (LyricLineDto raw in lyricsData.TimedLyricsData)
        {
            if (raw?.LyricLine is null)
            {
                throw InnerTubeException.UnexpectedResponse();
            }

            if (raw.CueRange is null)
            {
                return null;
            }

            if (raw.CueRange.StartTimeMilliseconds is null
                || !long.TryParse(raw.CueRange.StartTimeMilliseconds, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long milliseconds)
                || milliseconds < 0)
            {
                throw InnerTubeException.UnexpectedResponse();
            }

            string text = raw.LyricLine.Trim();
            double? end = long.TryParse(raw.CueRange.EndTimeMilliseconds, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long endMs)
                ? endMs / 1000.0
                : null;

            if (text.Length > 0)
            {
                cues.Add((text, milliseconds / 1000.0, end));
            }
        }

        if (cues.Count == 0)
        {
            return null;
        }

        List<(string Text, double Start, double? End)> sorted = [.. cues.OrderBy(static c => c.Start)];
        List<TimedLyrics.Line> lines = new(sorted.Count);
        for (int i = 0; i < sorted.Count; i++)
        {
            (string text, double start, double? cueEnd) = sorted[i];
            double? next = i + 1 < sorted.Count ? sorted[i + 1].Start : null;
            double? end = cueEnd is double e && e > start ? e : next;
            if (next is double limit && end is double value && value > limit)
            {
                end = limit;
            }

            lines.Add(WordTiming.CreateLine(text, start, end));
        }

        return new TimedLyrics(
            Lines: new EquatableList<TimedLyrics.Line>(lines),
            Source: lyricsData.SourceMessage);
    }

    [JsonSourceGenerationOptions(MaxDepth = 512)]
    [JsonSerializable(typeof(Response))]
    private sealed partial class TimedLyricsJsonContext : JsonSerializerContext;

    private sealed class Response
    {
        [JsonPropertyName("contents")]
        public ContentsDto? Contents { get; init; }
    }

    private sealed class ContentsDto
    {
        [JsonPropertyName("elementRenderer")]
        public ElementDto? ElementRenderer { get; init; }
    }

    private sealed class ElementDto
    {
        [JsonPropertyName("newElement")]
        public NewElementDto? NewElement { get; init; }
    }

    private sealed class NewElementDto
    {
        [JsonPropertyName("type")]
        public KindDto? Type { get; init; }
    }

    private sealed class KindDto
    {
        [JsonPropertyName("componentType")]
        public ComponentDto? ComponentType { get; init; }
    }

    private sealed class ComponentDto
    {
        [JsonPropertyName("model")]
        public ResponseModel? Model { get; init; }
    }

    private sealed class ResponseModel
    {
        [JsonPropertyName("timedLyricsModel")]
        public TimedModelDto? TimedLyricsModel { get; init; }

        [JsonPropertyName("musicMessageModel")]
        public MessageModelDto? MusicMessageModel { get; init; }
    }

    private sealed class MessageModelDto;

    private sealed class TimedModelDto
    {
        [JsonPropertyName("lyricsData")]
        public LyricsData? LyricsData { get; init; }
    }

    private sealed class LyricsData
    {
        [JsonPropertyName("timedLyricsData")]
        public List<LyricLineDto>? TimedLyricsData { get; init; }

        [JsonPropertyName("sourceMessage")]
        public string? SourceMessage { get; init; }
    }

    private sealed class LyricLineDto
    {
        [JsonPropertyName("lyricLine")]
        public string? LyricLine { get; init; }

        [JsonPropertyName("cueRange")]
        public CueDto? CueRange { get; init; }
    }

    private sealed class CueDto
    {
        [JsonPropertyName("startTimeMilliseconds")]
        public string? StartTimeMilliseconds { get; init; }

        [JsonPropertyName("endTimeMilliseconds")]
        [JsonConverter(typeof(LenientOptionalStringConverter))]
        public string? EndTimeMilliseconds { get; init; }
    }

    /// <summary>Matches Swift's <c>try? container.decodeIfPresent(String.self, forKey: .endTimeMilliseconds)</c>: non-string values become <see langword="null"/>.</summary>
    private sealed class LenientOptionalStringConverter : JsonConverter<string?>
    {
        public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.String)
            {
                return reader.GetString();
            }

            reader.Skip();
            return null;
        }

        public override void Write(Utf8JsonWriter writer, string? value, JsonSerializerOptions options)
        {
            if (value is null)
            {
                writer.WriteNullValue();
            }
            else
            {
                writer.WriteStringValue(value);
            }
        }
    }
}
