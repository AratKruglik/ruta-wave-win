using System.Buffers;
using System.Text;
using System.Text.Json;
using RutaWave.Music.SharedKernel;

namespace RutaWave.PlayerEngine;

/// <summary>
/// Trim-safe JSON argument array writers for <c>bridge.js</c> invocations (no reflection).
/// </summary>
internal static class BridgeJson
{
    public static string SingleNumber(double value) =>
        Write(writer =>
        {
            writer.WriteStartArray();
            writer.WriteNumberValue(value);
            writer.WriteEndArray();
        });

    public static string Row(int index, string videoId, string? setVideoId) =>
        Write(writer =>
        {
            writer.WriteStartArray();
            writer.WriteNumberValue(index);
            writer.WriteStringValue(videoId);
            WriteNullableString(writer, setVideoId);
            writer.WriteEndArray();
        });

    public static string Move(int from, string videoId, string? setVideoId, int to) =>
        Write(writer =>
        {
            writer.WriteStartArray();
            writer.WriteNumberValue(from);
            writer.WriteStringValue(videoId);
            WriteNullableString(writer, setVideoId);
            writer.WriteNumberValue(to);
            writer.WriteEndArray();
        });

    public static string Enqueue(IReadOnlyList<VideoId> videoIds, bool playNext) =>
        Write(writer =>
        {
            writer.WriteStartArray();
            WriteVideoIds(writer, videoIds);
            writer.WriteBooleanValue(playNext);
            writer.WriteEndArray();
        });

    public static string Append(IReadOnlyList<VideoId> videoIds) =>
        Write(writer =>
        {
            writer.WriteStartArray();
            WriteVideoIds(writer, videoIds);
            writer.WriteEndArray();
        });

    private static void WriteVideoIds(Utf8JsonWriter writer, IReadOnlyList<VideoId> videoIds)
    {
        writer.WriteStartArray();
        for (int i = 0; i < videoIds.Count; i++)
        {
            writer.WriteStringValue(videoIds[i].RawValue);
        }

        writer.WriteEndArray();
    }

    private static void WriteNullableString(Utf8JsonWriter writer, string? value)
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

    internal static string Write(Action<Utf8JsonWriter> writeAction)
    {
        ArrayBufferWriter<byte> buffer = new();
        using (Utf8JsonWriter writer = new(buffer))
        {
            writeAction(writer);
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }
}
