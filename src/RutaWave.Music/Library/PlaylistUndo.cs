namespace RutaWave.Music.Library;

/// <summary>
/// The edits that undo a change to a playlist. The server has no insert-at-index, so a removed row comes back by being
/// re-added at the end and moved in front of the row that followed it.
/// </summary>
public static class PlaylistUndo
{
    /// <summary>For each removed row, the set id of the next row that survives; <see langword="null"/> when nothing survives after it.</summary>
    public static IReadOnlyList<string?> Placements(IReadOnlyList<int> removedIndexes, IReadOnlyList<string?> setVideoIds)
    {
        HashSet<int> removed = [.. removedIndexes];
        List<string?> result = new(removedIndexes.Count);
        foreach (int index in removedIndexes)
        {
            string? successor = null;
            for (int next = index + 1; next < setVideoIds.Count; next++)
            {
                if (!removed.Contains(next))
                {
                    successor = setVideoIds[next];
                    break;
                }
            }

            result.Add(successor);
        }

        return result;
    }

    /// <summary>
    /// The moves after re-adding removed rows, or <see langword="null"/> when the server did not add every row back.
    /// Rows that were last stay where the append put them; first-to-last order keeps rows that shared a successor in order.
    /// </summary>
    public static IReadOnlyList<PlaylistEdit>? RestoreMoves(IReadOnlyList<AddedPlaylistRow> added, IReadOnlyList<string?> placements)
    {
        if (added.Count != placements.Count)
        {
            return null;
        }

        List<PlaylistEdit> moves = [];
        for (int i = 0; i < added.Count; i++)
        {
            if (placements[i] is string before)
            {
                moves.Add(new PlaylistEdit.Move(added[i].SetVideoId, before));
            }
        }

        return moves;
    }

    public static IReadOnlyList<PlaylistEdit> Removing(IReadOnlyList<AddedPlaylistRow> added) =>
        [.. added.Select(row => new PlaylistEdit.Remove(row.VideoId, row.SetVideoId))];
}
