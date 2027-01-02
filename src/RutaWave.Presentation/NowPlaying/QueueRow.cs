using RutaWave.Music.Catalog;
using RutaWave.Music.Playback;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Components;

namespace RutaWave.Presentation.NowPlaying;

/// <summary>A row of Up next.</summary>
/// <param name="Key">Stays with the row while the queue around it changes.</param>
/// <param name="Song">Its <see cref="Track.PlaylistSetVideoId"/> is the key.</param>
public sealed record QueueRow(string Key, Track Song);

/// <summary>
/// Gives the rows of the queue their keys. The player replaces the whole queue with every message, so a row is found again by its
/// song, and the selection stays on it.
/// </summary>
internal sealed class QueueRowKeys
{
    private (VideoId VideoId, string? RowId)[] _rows = [];
    private string[] _keys = [];
    private int _last;

    public IReadOnlyList<string> Update(IReadOnlyList<QueueEntry> queue)
    {
        (VideoId, string?)[] rows = [.. queue.Select(entry => (entry.VideoId, entry.PlaylistSetVideoId))];
        ListChange change = ListChange.Between(_rows, rows);
        string[] keys = new string[rows.Length];
        int tail = change.Start + change.Added;
        Array.Copy(_keys, keys, change.Start);
        Array.Copy(_keys, change.Start + change.Removed, keys, tail, rows.Length - tail);

        // In between, as after a move, the copies of a song are taken in order.
        Dictionary<(VideoId, string?), Queue<string>> left = [];
        for (int i = change.Start; i < change.Start + change.Removed; i++)
        {
            if (!left.TryGetValue(_rows[i], out Queue<string>? copies))
            {
                left[_rows[i]] = copies = new Queue<string>();
            }

            copies.Enqueue(_keys[i]);
        }

        for (int i = change.Start; i < tail; i++)
        {
            keys[i] = left.TryGetValue(rows[i], out Queue<string>? copies) && copies.TryDequeue(out string? key)
                ? key
                : NowPlayingViewModel.QueueKey(_last++);
        }

        _rows = rows;
        _keys = keys;
        return keys;
    }
}
