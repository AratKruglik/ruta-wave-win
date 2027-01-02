using System.Globalization;
using RutaWave.Music.Catalog;
using RutaWave.Music.Playback;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Navigation;

namespace RutaWave.Presentation.NowPlaying;

/// <content>The queue: its rows, its edits, and the row or page that is playing.</content>
public sealed partial class NowPlayingViewModel
{
    public QueueInfo? QueueInfo { get; private set; }

    public bool CanEditQueue => Playback.Session.CanEdit;

    /// <summary>The mirrored queue as rows. A row's <see cref="Track.PlaylistSetVideoId"/> is <c>q&lt;index&gt;</c>, so a repeated video still selects as one row.</summary>
    public IReadOnlyList<Track> QueueSongs =>
    [
        .. Player.Queue.Select((entry, index) =>
        {
            QueueRef? details = _queueRefs.GetValueOrDefault(entry.VideoId);
            return new Track(
                entry.VideoId,
                entry.Title,
                Artists: details?.Artists ?? [new ItemRef(entry.Artist, null)],
                Album: details?.Album,
                Duration: TimeSpan.FromSeconds(entry.Duration),
                ThumbnailUrl: entry.ArtworkUrl,
                PlaylistSetVideoId: QueueKey(index));
        }),
    ];

    /// <summary>Where Ctrl+J goes: the clicked item the bar already shows, else the playing one. Rows keep highlighting the playing one.</summary>
    public VideoId? TrackToReveal => ClickedVideoId ?? Song?.VideoId;

    /// <summary>The page the queue plays from, when it has one: a playlist or an album's playlist. Radio and mixes have none.</summary>
    public Route? SourceRoute => SourceRouteOf(QueueInfo?.PlaylistId);

    /// <summary><see cref="SourceRoute"/> for Ctrl+J: until a clicked item starts, the queue is still the earlier track's.</summary>
    public Route? SourceToReveal => ClickedVideoId is null ? SourceRoute : null;

    private VideoId? ClickedVideoId => PendingItem switch
    {
        MusicItem.TrackItem { Value: var track } => track.VideoId,
        MusicItem.EpisodeItem { Value: var episode } => episode.VideoId,
        _ => null,
    };

    public static string QueueKey(int index) => string.Create(CultureInfo.InvariantCulture, $"q{index}");

    public static int? QueueIndex(string key) =>
        key.StartsWith('q') && int.TryParse(key.AsSpan(1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int index)
            ? index
            : null;

    public static Route? SourceRouteOf(string? playlistId) =>
        playlistId is not null
        && (playlistId.StartsWith("PL", StringComparison.Ordinal) || playlistId.StartsWith("OLAK", StringComparison.Ordinal))
            ? new Route.Playlist("VL" + playlistId)
            : null;

    /// <summary>The one row of <paramref name="tracks"/> that is playing: the queue position when it lines up with the list, else the first match.</summary>
    public int? CurrentRow(IReadOnlyList<Track> tracks)
    {
        if (Song is not { } current)
        {
            return null;
        }

        int? position = IndexOf(Player.Queue, entry => entry.IsCurrent);
        return position < tracks.Count && tracks[position.Value].VideoId == current.VideoId
            ? position
            : IndexOf(tracks, track => track.VideoId == current.VideoId);
    }

    /// <summary>As <see cref="TrackToReveal"/>, but picks the clicked row among duplicates.</summary>
    public int? RowToReveal(IReadOnlyList<Track> tracks)
    {
        if (ClickedVideoId is not { } clicked)
        {
            return CurrentRow(tracks);
        }

        int? row = PendingItem is MusicItem.TrackItem { Value: var track }
            ? IndexOf(tracks, candidate => candidate.RowKey() == track.RowKey())
            : null;
        return row ?? IndexOf(tracks, candidate => candidate.VideoId == clicked);
    }

    /// <summary>The first row with the track, for a list whose order has nothing to do with the queue (Library songs, History).</summary>
    public int? FirstRowToReveal(IEnumerable<VideoId?> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        return TrackToReveal is { } wanted ? IndexOf([.. rows], id => id == wanted) : null;
    }

    public int? RowToReveal(IReadOnlyList<Episode> episodes) =>
        IndexOf(episodes, episode => episode.VideoId == TrackToReveal);

    public void Jump(int index)
    {
        if (!IsRepeatedClick(string.Create(CultureInfo.InvariantCulture, $"jump:{index}")))
        {
            Playback.Jump(index);
        }
    }

    public void Enqueue(IReadOnlyList<VideoId> videoIds, bool playNext) => Playback.Enqueue(videoIds, playNext);

    public void Enqueue(MusicItem item, bool playNext) => Playback.Enqueue(item, playNext);

    /// <summary>One batch for the whole drop. False when the queue is locked or the drop holds nothing to queue.</summary>
    public bool Enqueue(IReadOnlyList<TrackDrag> drags, bool playNext)
    {
        if (!CanEditQueue)
        {
            return false;
        }

        List<VideoId> ids = [];
        List<WatchTarget> targets = [];
        foreach (TrackDrag drag in drags)
        {
            foreach (string videoId in drag.VideoIds)
            {
                if (VideoId.TryCreate(videoId, out VideoId id))
                {
                    ids.Add(id);
                }
            }

            if (drag.VideoIds.Count == 0 && drag.PlaylistId is { } playlistId)
            {
                targets.Add(new WatchTarget(PlaylistId: PlaylistId.TryCreate(playlistId, out PlaylistId list) ? list : null));
            }
        }

        if (targets.Count > 0)
        {
            Playback.EnqueueCollection(targets, ids, playNext);
        }
        else if (ids.Count > 0)
        {
            Playback.Enqueue(ids, playNext);
        }
        else
        {
            return false;
        }

        return true;
    }

    public void RemoveQueueItem(int index) => Playback.RemoveQueueItem(index);

    public void RemoveQueueItems(IReadOnlyList<int> indexes) => Playback.RemoveQueueItems(indexes);

    public void MoveQueueItem(int from, int to) => Playback.MoveQueueItem(from, to);

    public void PlayNext(int queueIndex) => Playback.PlayNext(queueIndex);

    public void SelectChip(QueueChip chip)
    {
        if (!CanEditQueue || Song is null)
        {
            return;
        }

        Playback.SelectUpNext(chip.Target);
        // The reload needs the waiting state, or a toggle meant as Pause would read as Play.
        MarkPending(null);
        Publish();
    }

    private static int? IndexOf<T>(IReadOnlyList<T> items, Func<T, bool> predicate)
    {
        for (int i = 0; i < items.Count; i++)
        {
            if (predicate(items[i]))
            {
                return i;
            }
        }

        return null;
    }
}
