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

            if (!TryGetOptionalString(root, "type", out string? type) || type is null
                || !TryGetOptionalBool(root, "paused", out bool? paused)
                || !TryGetOptionalDouble(root, "time", out double? time)
                || !TryGetOptionalDouble(root, "volume", out double? volume)
                || !TryGetOptionalBool(root, "muted", out bool? muted)
                || !TryGetOptionalString(root, "status", out string? status)
                || !TryGetOptionalString(root, "repeatMode", out string? repeatMode)
                || !TryGetOptionalBool(root, "shuffle", out bool? shuffle)
                || !TryGetOptionalItems(root, out List<QueueEntryParser.Raw>? items)
                || !TryGetOptionalInteger(root, "offset", out long? offset)
                || !TryGetOptionalBool(root, "ad", out bool? ad)
                || !TryGetOptionalBool(root, "buffering", out bool? buffering)
                || !TryGetOptionalString(root, "kind", out string? kind)
                || !TryGetOptionalString(root, "videoId", out string? videoId)
                || time < 0)
            {
                return null;
            }

            return type switch
            {
                "ready" => new Ready(),
                "song" => SongInfoParser.Parse(utf8, usePodcastParticipantAsArtist) is { } parsed
                    ? new Song(parsed.Song, parsed.ArtworkWithQuery)
                    : null,
                "playback" => paused is { } isPaused && time is { } playbackTime
                    ? new Playback(isPaused, playbackTime)
                    : null,
                "time" => time is { } tick ? new Time(tick) : null,
                "volume" => volume is { } level and >= 0 and <= 100 && muted is { } isMuted
                    ? new Volume(level / 100.0, isMuted)
                    : null,
                "like" => status is not null && PageStates.ParseLikeStatus(status) is { } likeStatus
                    ? new Like(likeStatus, videoId is not null && VideoId.TryCreate(videoId, out VideoId likedId) ? likedId : null)
                    : null,
                "repeat" => repeatMode is not null && PageStates.ParseRepeatMode(repeatMode) is { } mode
                    ? new Repeat(mode)
                    : null,
                "shuffle" => shuffle is { } enabled ? new Shuffle(enabled) : null,
                "queue" => DecodeQueue(items, offset ?? 0),
                "ad" => ad is { } playing ? new Ad(playing) : null,
                "buffering" => buffering is { } isBuffering ? new Buffering(isBuffering) : null,
                "error" => kind == "unavailable"
                    && videoId is not null
                    && VideoId.TryCreate(videoId, out VideoId unavailableId)
                    ? new Unavailable(unavailableId)
                    : null,
                _ => null,
            };
        }
        // GetString throws InvalidOperationException for a lone surrogate escape that Parse accepts.
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    private static Queue? DecodeQueue(List<QueueEntryParser.Raw>? items, long offset)
    {
        // Adding this to queue indices must never overflow.
        if (offset is < 0 or > PlayerRules.MaxQueueOffset || items is null)
        {
            return null;
        }

        IReadOnlyList<QueueEntry>? parsed = QueueEntryParser.Parse(items);
        return parsed is null ? null : new Queue(new EquatableList<QueueEntry>(parsed), (int)offset);
    }

    private static bool TryGetOptionalItems(JsonElement root, out List<QueueEntryParser.Raw>? items)
    {
        items = null;
        if (!root.TryGetProperty("items", out JsonElement itemsEl) || itemsEl.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (itemsEl.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        List<QueueEntryParser.Raw> raws = new(itemsEl.GetArrayLength());
        foreach (JsonElement item in itemsEl.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object
                || !TryGetOptionalString(item, "videoId", out string? videoId) || videoId is null
                || !TryGetOptionalString(item, "title", out string? title) || title is null
                || !TryGetOptionalString(item, "artist", out string? artist) || artist is null
                || !TryGetOptionalString(item, "artwork", out string? artwork)
                || !TryGetOptionalString(item, "length", out string? length)
                || !TryGetOptionalBool(item, "selected", out bool? selected)
                || !TryGetOptionalString(item, "setId", out string? setId))
            {
                return false;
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

        items = raws;
        return true;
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

    private static bool TryGetOptionalBool(JsonElement element, string name, out bool? value)
    {
        value = null;
        if (!element.TryGetProperty(name, out JsonElement prop) || prop.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (prop.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            return false;
        }

        value = prop.GetBoolean();
        return true;
    }

    private static bool TryGetOptionalDouble(JsonElement element, string name, out double? value)
    {
        value = null;
        if (!element.TryGetProperty(name, out JsonElement prop) || prop.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (prop.ValueKind != JsonValueKind.Number || !prop.TryGetDouble(out double number) || !double.IsFinite(number))
        {
            return false;
        }

        value = number;
        return true;
    }

    /// <summary>Swift's Int takes any whole JSON number, so 1.0 and 1e3 count.</summary>
    private static bool TryGetOptionalInteger(JsonElement element, string name, out long? value)
    {
        value = null;
        if (!TryGetOptionalDouble(element, name, out double? number))
        {
            return false;
        }

        if (number is not { } whole)
        {
            return true;
        }

        if (whole != Math.Truncate(whole) || Math.Abs(whole) >= 9.2e18)
        {
            return false;
        }

        value = (long)whole;
        return true;
    }
}
