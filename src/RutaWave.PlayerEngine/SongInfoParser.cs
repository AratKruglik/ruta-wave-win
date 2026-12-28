using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using RutaWave.Music.Playback;
using RutaWave.Music.SharedKernel;

namespace RutaWave.PlayerEngine;

internal static partial class SongInfoParser
{
    private const int MaxNameBytes = 1024;

    // Order matters and each pattern replaces its first match only, as in the macOS app.
    private static readonly Regex[] CleanupPatterns =
    [
        TopicRegex(),
        VevoRegex(),
        OfficialRegex(),
        LyricsVisualizerAudioRegex(),
        PerformanceVideoRegex(),
        ClipOfficialRegex(),
        VideoVersionRegex(),
        HdHqAudioRegex(),
        LiveRegex(),
        FourKUpgradeRegex(),
    ];

    internal readonly record struct Parsed(SongInfo Song, Uri? ArtworkWithQuery);

    public static string CleanupName(string name)
    {
        string result = name;
        foreach (Regex pattern in CleanupPatterns)
        {
            result = pattern.Replace(result, string.Empty, count: 1);
        }

        return result;
    }

    /// <summary>For a podcast episode the page's author is the show; the channel owner is the default artist.</summary>
    public static Parsed? Parse(ReadOnlySpan<byte> utf8Json, bool usePodcastParticipantAsArtist = false)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(utf8Json.ToArray());
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("videoDetails", out JsonElement details)
                || details.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            if (!TryGetRequiredString(details, "videoId", out string rawVideoId)
                || !TryGetRequiredString(details, "title", out string rawTitle)
                || !TryGetRequiredString(details, "author", out string rawAuthor))
            {
                return null;
            }

            if (!VideoId.TryCreate(rawVideoId, out VideoId videoId))
            {
                return null;
            }

            Uri url = PlayerRules.WatchUrl(videoId);

            Uri? original = null;
            if (details.TryGetProperty("thumbnail", out JsonElement thumbnail) && thumbnail.ValueKind != JsonValueKind.Null)
            {
                if (thumbnail.ValueKind != JsonValueKind.Object
                    || !thumbnail.TryGetProperty("thumbnails", out JsonElement thumbnails)
                    || thumbnails.ValueKind != JsonValueKind.Array)
                {
                    return null;
                }

                string? lastUrl = null;
                foreach (JsonElement item in thumbnails.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object || !TryGetRequiredString(item, "url", out string itemUrl))
                    {
                        return null;
                    }

                    lastUrl = itemUrl;
                }

                if (lastUrl is not null)
                {
                    original = PlayerRules.ArtworkUrl(lastUrl);
                }
            }

            Uri? stripped = StripQuery(original);

            if (!BridgeMessage.TryGetOptionalString(details, "musicVideoType", out string? musicVideoType)
                || !BridgeMessage.TryGetOptionalString(details, "lengthSeconds", out string? lengthText))
            {
                return null;
            }

            JsonElement renderer = default;
            if (root.TryGetProperty("microformat", out JsonElement microformat) && microformat.ValueKind != JsonValueKind.Null)
            {
                if (microformat.ValueKind != JsonValueKind.Object)
                {
                    return null;
                }

                if (microformat.TryGetProperty("microformatDataRenderer", out renderer)
                    && renderer.ValueKind is not (JsonValueKind.Object or JsonValueKind.Null))
                {
                    return null;
                }
            }

            string artist = rawAuthor;
            PlaylistId? playlistId = null;
            if (renderer.ValueKind == JsonValueKind.Object)
            {
                if (musicVideoType == "MUSIC_VIDEO_TYPE_PODCAST_EPISODE"
                    && !usePodcastParticipantAsArtist
                    && renderer.TryGetProperty("pageOwnerDetails", out JsonElement ownerDetails)
                    && ownerDetails.ValueKind == JsonValueKind.Object
                    && GetOptionalString(ownerDetails, "name") is { Length: > 0 } ownerName)
                {
                    artist = ownerName;
                }

                playlistId = ExtractPlaylistId(GetOptionalString(renderer, "urlCanonical"));
            }

            double duration = 0;
            if (lengthText is not null
                && double.TryParse(lengthText, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsedDuration)
                && double.IsFinite(parsedDuration)
                && parsedDuration >= 0)
            {
                duration = parsedDuration;
            }

            SongInfo song = new(
                VideoId: videoId,
                Title: CleanupName(TruncateUtf8(rawTitle, MaxNameBytes)),
                Artist: CleanupName(TruncateUtf8(artist, MaxNameBytes)),
                Duration: duration,
                Url: url,
                Album: null,
                ArtworkUrl: stripped ?? original,
                Elapsed: 0,
                IsPaused: false,
                PlaylistId: playlistId);

            return new Parsed(song, original);
        }
        // GetString throws InvalidOperationException for a lone surrogate escape that Parse accepts.
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    internal static string TruncateUtf8(string value, int maxBytes)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(value);
        if (bytes.Length <= maxBytes)
        {
            return value;
        }

        // Decoding with ReplacementFallback matches Swift's String(decoding: utf8.prefix(maxNameBytes), as: UTF8.self).
        return Encoding.UTF8.GetString(bytes, 0, maxBytes);
    }

    private static Uri? StripQuery(Uri? url)
    {
        if (url is null)
        {
            return null;
        }

        if (string.IsNullOrEmpty(url.Query))
        {
            return url;
        }

        UriBuilder builder = new(url) { Query = string.Empty };
        return builder.Uri;
    }

    private static PlaylistId? ExtractPlaylistId(string? canonical)
    {
        if (canonical is null || !Uri.TryCreate(canonical, UriKind.Absolute, out Uri? uri))
        {
            return null;
        }

        string query = uri.Query;
        if (string.IsNullOrEmpty(query))
        {
            return null;
        }

        foreach (string part in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = part.IndexOf('=');
            if (eq <= 0)
            {
                continue;
            }

            string key = Uri.UnescapeDataString(part[..eq]);
            if (key == "list")
            {
                string value = Uri.UnescapeDataString(part[(eq + 1)..]);
                return PlaylistId.TryCreate(value, out PlaylistId id) ? id : null;
            }
        }

        return null;
    }

    private static bool TryGetRequiredString(JsonElement element, string propertyName, out string value)
    {
        if (element.TryGetProperty(propertyName, out JsonElement prop) && prop.ValueKind == JsonValueKind.String)
        {
            value = prop.GetString() ?? string.Empty;
            return true;
        }

        value = string.Empty;
        return false;
    }

    /// <summary>Swift reads these fields with <c>try?</c>: a value it cannot decode is the same as none.</summary>
    private static string? GetOptionalString(JsonElement element, string propertyName)
    {
        try
        {
            return element.TryGetProperty(propertyName, out JsonElement prop) && prop.ValueKind == JsonValueKind.String
                ? prop.GetString()
                : null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    [GeneratedRegex(@"\s*(- topic)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TopicRegex();

    [GeneratedRegex(@"\s*vevo$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex VevoRegex();

    [GeneratedRegex(@"\s*[(|\[]official(.*?)[)|\]]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OfficialRegex();

    [GeneratedRegex(@"\s*[(|\[]((lyrics?|visualizer|audio)\s*(video)?)[)|\]]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LyricsVisualizerAudioRegex();

    [GeneratedRegex(@"\s*[(|\[](performance video)[)|\]]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PerformanceVideoRegex();

    [GeneratedRegex(@"\s*[(|\[](clip official)[)|\]]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ClipOfficialRegex();

    [GeneratedRegex(@"\s*[(|\[](video version)[)|\]]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex VideoVersionRegex();

    [GeneratedRegex(@"\s*[(|\[](HD|HQ)\s*?(?:audio)?[)|\]]$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HdHqAudioRegex();

    [GeneratedRegex(@"\s*[(|\[](live)[)|\]]$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LiveRegex();

    [GeneratedRegex(@"\s*[(|\[]4K\s*?(?:upgrade)?[)|\]]$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FourKUpgradeRegex();
}
