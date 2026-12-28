using System.Text;
using System.Text.Json;
using RutaWave.Music.Playback;
using RutaWave.Music.SharedKernel;

namespace RutaWave.PlayerEngine;

/// <summary>
/// Decoded messages from <c>bridge.js</c>.
/// WebView2 note (row 3.3): <c>bridge.js</c> posts a JSON <b>string</b> so this 256 KiB UTF-8 byte cap
/// behaves identically to macOS; pass <c>TryGetWebMessageAsString()</c> directly to <see cref="Decode"/>.
/// </summary>
internal abstract record BridgeMessage
{
    public const int MaxBytes = 256 * 1024;

    private BridgeMessage() { }

    public sealed record Ready : BridgeMessage;
    public sealed record Song(SongInfo Info, Uri? ArtworkWithQuery) : BridgeMessage;
    public sealed record Playback(bool IsPaused, double Elapsed) : BridgeMessage;
    public sealed record Time(double Elapsed) : BridgeMessage;
    public sealed record Volume(double Level, bool IsMuted) : BridgeMessage;
    public sealed record Like(LikeStatus Status, VideoId? VideoId) : BridgeMessage;
    public sealed record Repeat(RepeatMode Mode) : BridgeMessage;
    public sealed record Shuffle(bool Enabled) : BridgeMessage;
    public sealed record Queue(EquatableList<QueueEntry> Items, int Offset) : BridgeMessage;
    public sealed record Ad(bool Playing) : BridgeMessage;
    public sealed record Buffering(bool IsBuffering) : BridgeMessage;
    public sealed record Unavailable(VideoId VideoId) : BridgeMessage;

    public static BridgeMessage? Decode(string? body, bool usePodcastParticipantAsArtist = false)
    {
        if (body is null)
        {
            return null;
        }

        int byteCount = Encoding.UTF8.GetByteCount(body);
        if (byteCount > MaxBytes)
        {
            return null;
        }

        byte[] utf8 = Encoding.UTF8.GetBytes(body);
        try
        {
            using JsonDocument doc = JsonDocument.Parse(utf8);
            JsonElement root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            if (!TryGetString(root, "type", out string type))
            {
                return null;
            }

            double? time = null;
            if (root.TryGetProperty("time", out JsonElement timeEl))
            {
                if (timeEl.ValueKind != JsonValueKind.Number || !timeEl.TryGetDouble(out double t) || !double.IsFinite(t) || t < 0)
                {
                    if (timeEl.ValueKind != JsonValueKind.Null)
                    {
                        return null;
                    }
                }
                else
                {
                    time = t;
                }
            }

            return type switch
            {
                "ready" => new Ready(),
                "song" => SongInfoParser.Parse(utf8, usePodcastParticipantAsArtist) is { } parsed
                    ? new Song(parsed.Song, parsed.ArtworkWithQuery)
                    : null,
                "playback" => TryGetBool(root, "paused", out bool paused) && time is { } playbackTime
                    ? new Playback(paused, playbackTime)
                    : null,
                "time" => time is { } tick ? new Time(tick) : null,
                "volume" => TryGetDouble(root, "volume", out double volume)
                    && TryGetBool(root, "muted", out bool muted)
                    && double.IsFinite(volume)
                    && volume is >= 0 and <= 100
                    ? new Volume(volume / 100.0, muted)
                    : null,
                "like" => DecodeLike(root),
                "repeat" => TryGetString(root, "repeatMode", out string repeatRaw)
                    && PageStates.ParseRepeatMode(repeatRaw) is { } mode
                    ? new Repeat(mode)
                    : null,
                "shuffle" => TryGetBool(root, "shuffle", out bool shuffle)
                    ? new Shuffle(shuffle)
                    : null,
                "queue" => DecodeQueue(root),
                "ad" => TryGetBool(root, "ad", out bool ad) ? new Ad(ad) : null,
                "buffering" => TryGetBool(root, "buffering", out bool buffering) ? new Buffering(buffering) : null,
                "error" => TryGetString(root, "kind", out string kind)
                    && kind == "unavailable"
                    && TryGetString(root, "videoId", out string errId)
                    && VideoId.TryCreate(errId, out VideoId unavailableId)
                    ? new Unavailable(unavailableId)
                    : null,
                _ => null,
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static Like? DecodeLike(JsonElement root)
    {
        if (!TryGetString(root, "status", out string statusRaw)
            || PageStates.ParseLikeStatus(statusRaw) is not { } status)
        {
            return null;
        }

        if (!TryGetOptionalString(root, "videoId", out string? rawVideoId))
        {
            return null;
        }

        VideoId? videoId = null;
        if (rawVideoId is not null && VideoId.TryCreate(rawVideoId, out VideoId parsed))
        {
            videoId = parsed;
        }

        return new Like(status, videoId);
    }

    private static Queue? DecodeQueue(JsonElement root)
    {
        int offset = 0;
        if (root.TryGetProperty("offset", out JsonElement offsetEl) && offsetEl.ValueKind != JsonValueKind.Null)
        {
            if (offsetEl.ValueKind != JsonValueKind.Number || !offsetEl.TryGetInt32(out offset))
            {
                return null;
            }
        }

        // Adding this to queue indices must never overflow.
        if (offset is < 0 or > PlayerRules.MaxQueueOffset)
        {
            return null;
        }

        if (!root.TryGetProperty("items", out JsonElement itemsEl) || itemsEl.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        List<QueueEntryParser.Raw> raws = new(itemsEl.GetArrayLength());
        foreach (JsonElement item in itemsEl.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            bool? selected = null;
            if (item.TryGetProperty("selected", out JsonElement selEl) && selEl.ValueKind != JsonValueKind.Null)
            {
                if (selEl.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                {
                    return null;
                }

                selected = selEl.GetBoolean();
            }

            if (!TryGetOptionalString(item, "videoId", out string? videoId)
                || !TryGetOptionalString(item, "title", out string? title)
                || !TryGetOptionalString(item, "artist", out string? artist)
                || !TryGetOptionalString(item, "artwork", out string? artwork)
                || !TryGetOptionalString(item, "length", out string? length)
                || !TryGetOptionalString(item, "setId", out string? setId))
            {
                return null;
            }

            raws.Add(new QueueEntryParser.Raw(
                VideoId: videoId,
                Title: title,
                Artist: artist,
                Artwork: artwork,
                Length: length,
                Selected: selected,
                SetId: setId));
        }

        IReadOnlyList<QueueEntry>? parsed = QueueEntryParser.Parse(raws);
        return parsed is null ? null : new Queue(new EquatableList<QueueEntry>(parsed), offset);
    }

    private static bool TryGetString(JsonElement element, string name, out string value)
    {
        if (element.TryGetProperty(name, out JsonElement prop) && prop.ValueKind == JsonValueKind.String)
        {
            value = prop.GetString() ?? string.Empty;
            return true;
        }

        value = string.Empty;
        return false;
    }

    internal static bool TryGetOptionalString(JsonElement element, string name, out string? value)
    {
        if (!element.TryGetProperty(name, out JsonElement prop) || prop.ValueKind == JsonValueKind.Null)
        {
            value = null;
            return true;
        }

        if (prop.ValueKind == JsonValueKind.String)
        {
            value = prop.GetString();
            return true;
        }

        value = null;
        return false;
    }

    private static bool TryGetBool(JsonElement element, string name, out bool value)
    {
        if (element.TryGetProperty(name, out JsonElement prop) && prop.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            value = prop.GetBoolean();
            return true;
        }

        value = false;
        return false;
    }

    private static bool TryGetDouble(JsonElement element, string name, out double value)
    {
        if (element.TryGetProperty(name, out JsonElement prop) && prop.ValueKind == JsonValueKind.Number && prop.TryGetDouble(out value))
        {
            return true;
        }

        value = 0;
        return false;
    }
}
