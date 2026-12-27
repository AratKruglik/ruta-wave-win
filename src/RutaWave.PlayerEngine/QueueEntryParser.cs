using RutaWave.Music.Playback;
using RutaWave.Music.SharedKernel;

namespace RutaWave.PlayerEngine;

internal static class QueueEntryParser
{
    private const int MaxNameBytes = 1024;
    private const int MaxSetIdLength = 128;

    internal sealed record Raw(
        string? VideoId,
        string? Title,
        string? Artist,
        string? Artwork,
        string? Length,
        bool? Selected,
        string? SetId);

    public static QueueEntry? Make(Raw raw)
    {
        if (raw.VideoId is null || raw.Title is null || raw.Artist is null)
        {
            return null;
        }

        if (!VideoId.TryCreate(raw.VideoId, out VideoId videoId))
        {
            return null;
        }

        if ((raw.SetId?.Length ?? 0) > MaxSetIdLength)
        {
            return null;
        }

        // A live stream or a localized label has no m:ss length; the row still counts, or every later index would shift.
        double duration = raw.Length is not null ? PlayerRules.ParseDuration(raw.Length) ?? 0 : 0;

        return new QueueEntry(
            VideoId: videoId,
            Title: SongInfoParser.TruncateUtf8(raw.Title, MaxNameBytes),
            Artist: SongInfoParser.TruncateUtf8(raw.Artist, MaxNameBytes),
            ArtworkUrl: raw.Artwork is not null ? PlayerRules.ArtworkUrl(raw.Artwork) : null,
            Duration: duration,
            IsCurrent: raw.Selected ?? false,
            PlaylistSetVideoId: raw.SetId);
    }

    /// <summary>A single invalid row rejects the whole list: dropping it would shift every later index.</summary>
    public static IReadOnlyList<QueueEntry>? Parse(IReadOnlyList<Raw> raws)
    {
        if (raws.Count > PlayerRules.MaxQueueItems)
        {
            return null;
        }

        List<QueueEntry> items = new(raws.Count);
        foreach (Raw raw in raws)
        {
            QueueEntry? item = Make(raw);
            if (item is null)
            {
                return null;
            }

            items.Add(item);
        }

        return items;
    }
}
