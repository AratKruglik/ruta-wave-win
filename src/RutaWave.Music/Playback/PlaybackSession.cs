using RutaWave.Music.SharedKernel;

namespace RutaWave.Music.Playback;

/// <summary>
/// The queue as the player last reported it, and the rules for changing it. The queue itself belongs to the player's
/// page, so this never holds changes of its own: it decides which commands are allowed against the latest mirror.
/// </summary>
public readonly struct PlaybackSession : IEquatable<PlaybackSession>
{
    public IReadOnlyList<QueueEntry> Queue { get; }

    /// <summary>False before the player is ready and while an ad plays.</summary>
    public bool CanEdit { get; }

    public PlaybackSession(IReadOnlyList<QueueEntry> queue, bool canEdit)
    {
        Queue = queue;
        CanEdit = canEdit;
    }

    public PlaybackSession(IPlayerPort player)
        : this(player.Queue, player.IsReady && !player.IsAd)
    {
    }

    public int? CurrentIndex
    {
        get
        {
            for (int i = 0; i < Queue.Count; i++)
            {
                if (Queue[i].IsCurrent)
                {
                    return i;
                }
            }

            return null;
        }
    }

    /// <summary>The playing row cannot be removed: the page would skip to the next one.</summary>
    public bool CanRemove(int index) =>
        CanEdit && index >= 0 && index < Queue.Count && !Queue[index].IsCurrent;

    /// <summary>The rows to remove, highest index first so earlier indices stay valid while the removals land.</summary>
    public IReadOnlyList<int> Removals(IReadOnlyList<int> indexes)
    {
        HashSet<int> unique = [];
        foreach (int index in indexes)
        {
            if (CanRemove(index))
            {
                unique.Add(index);
            }
        }

        List<int> result = [.. unique];
        result.Sort(static (a, b) => b.CompareTo(a));
        return result;
    }

    /// <summary>The songs one request may carry: the first ones of a longer batch. <see langword="null"/> when nothing may be added.</summary>
    public IReadOnlyList<VideoId>? Enqueueable(IReadOnlyList<VideoId> videoIds)
    {
        if (!CanEdit || videoIds.Count == 0)
        {
            return null;
        }

        // A copy: the caller may clear its own list while the batch waits for confirmation or Undo.
        return [.. videoIds.Take(PlaybackRules.MaxEnqueueBatch)];
    }

    public bool CanMove(int from, int to) =>
        CanEdit && from != to && from >= 0 && from < Queue.Count && to >= 0 && to < Queue.Count;

    /// <summary>Where "Play next" puts the row at <paramref name="index"/>, or <see langword="null"/> when it is already there or is the playing row.</summary>
    public int? PlayNextDestination(int index)
    {
        int? current = CurrentIndex;
        if (current is null || index == current.Value)
        {
            return null;
        }

        int destination = index > current.Value ? current.Value + 1 : current.Value;
        return destination == index ? null : destination;
    }

    /// <summary>
    /// The rows an earlier enqueue of <paramref name="videoIds"/> added, found by video id because the page has no insert-at-index.
    /// Highest index first.
    /// </summary>
    public IReadOnlyList<int> RowsAdded(IReadOnlyList<VideoId> videoIds, bool playNext)
    {
        int start;
        if (playNext)
        {
            int? current = CurrentIndex;
            if (current is null)
            {
                return [];
            }

            start = current.Value + 1;
        }
        else
        {
            start = Queue.Count - videoIds.Count;
        }

        int end = start + videoIds.Count;
        if (start < 0 || end > Queue.Count)
        {
            return [];
        }

        List<int> result = [];
        for (int i = end - 1; i >= start; i--)
        {
            if (Queue[i].VideoId == videoIds[i - start])
            {
                result.Add(i);
            }
        }

        return result;
    }

    public bool Equals(PlaybackSession other) =>
        CanEdit == other.CanEdit && Queue.SequenceEqual(other.Queue);

    public override bool Equals(object? obj) => obj is PlaybackSession other && Equals(other);

    public override int GetHashCode()
    {
        HashCode hash = new();
        hash.Add(CanEdit);
        foreach (QueueEntry entry in Queue)
        {
            hash.Add(entry);
        }

        return hash.ToHashCode();
    }

    public static bool operator ==(PlaybackSession left, PlaybackSession right) => left.Equals(right);
    public static bool operator !=(PlaybackSession left, PlaybackSession right) => !left.Equals(right);
}
