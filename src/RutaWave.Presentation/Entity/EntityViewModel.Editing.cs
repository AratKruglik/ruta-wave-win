using RutaWave.Music.Library;
using RutaWave.Music.SharedKernel;
using RutaWave.Music.Catalog;
using RutaWave.Presentation.Library;
using RutaWave.Presentation.Localization;
using RutaWave.Presentation.NowPlaying;
using RutaWave.Presentation.Shell;

namespace RutaWave.Presentation.Entity;

// The edits of an own playlist.
public sealed partial class EntityViewModel
{
    /// <summary>One row to move: <c>Before</c> is the row it goes in front of, <see langword="null"/> the end of the list.</summary>
    private sealed record RowMove(string Key, string? Before);

    /// <param name="Undo">Puts each moved row back, in list order, in front of the row that followed it.</param>
    private sealed record Reordering(IReadOnlyList<PlaylistEdit> Edits, EquatableList<Track> Previous, IReadOnlyList<RowMove> Undo);

    public bool CanEdit => Page is EntityPage.Playlist { Value.IsOwned: true } && !IsLikedMusic;

    public bool CanEditPrivacy => Page is EntityPage.Playlist { Value.Privacy: not null };

    public NewPlaylistDraft? EditDraft => Page is EntityPage.Playlist { Value: var playlist } ? NewPlaylistDraft.Of(playlist) : null;

    /// <summary>Sends only the changed fields. Undo sends the previous values. Tells whether the playlist now matches the draft.</summary>
    public async Task<bool> EditDetailsAsync(NewPlaylistDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (!CanEdit || EditDraft is not { } original || EditableId() is not { } browseId)
        {
            return false;
        }

        IReadOnlyList<PlaylistEdit> edits = draft.EditsFrom(original);
        if (edits.Count == 0)
        {
            return true;
        }

        int captured = _generation;
        try
        {
            await _loader.Edit(browseId, edits);
            if (_generation != captured)
            {
                return false;
            }

            ShowUndoable(
                _strings.GetString(StringKeys.PlaylistUpdated),
                StringKeys.EditPlaylistDetails,
                EditStep(original.EditsFrom(draft), edits, isUndo: true));
            Retry();
            _onLibraryChange(new LibraryChange.PlaylistDetails());
            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (_generation == captured)
            {
                _toasts.ShowFailure(_strings.GetString(StringKeys.CouldntUpdateThePlaylist), ex);
            }

            return false;
        }
    }

    /// <summary>Shown at once; a failure restores the rows. Rows without a set id (not loaded from this playlist) cannot be removed.</summary>
    public void RemoveRows(IReadOnlyList<string> keys)
    {
        if (!CanEdit || State is not EntityState.Loaded { Content.Tracks: var before } || EditableId() is not { } browseId)
        {
            return;
        }

        List<int> indexes = RowsOf(before, [.. keys]);
        if (indexes.Count == 0)
        {
            return;
        }

        List<Track> removed = [.. indexes.Select(index => before[index])];
        HashSet<string> removedKeys = [.. removed.Select(track => track.RowKey())];
        SetTracks([.. before.Where(track => !removedKeys.Contains(track.RowKey()))]);
        _ = RemoveAsync(browseId, removed, PlaylistUndo.Placements(indexes, SetVideoIds(before)), before, _generation);
    }

    /// <summary>Moves rows as one block in front of another row, or to the end. Shown at once, with rollback.</summary>
    public void MoveRows(IReadOnlyList<string> keys, string? beforeKey)
    {
        if (CanEdit && EditableId() is { } browseId && Reorder(keys, beforeKey) is { } move)
        {
            _ = MoveAsync(browseId, move, _generation);
        }
    }

    private static List<int> RowsOf(EquatableList<Track> tracks, HashSet<string> keys) =>
        [.. Enumerable.Range(0, tracks.Count).Where(i => tracks[i].PlaylistSetVideoId is not null && keys.Contains(tracks[i].RowKey()))];

    private static string?[] SetVideoIds(EquatableList<Track> tracks) => [.. tracks.Select(track => track.PlaylistSetVideoId)];

    /// <summary><see langword="null"/> when nothing may be sent: a retired model belongs to an earlier identity.</summary>
    private string? EditableId() =>
        !_isRetired && Kind is EntityKind.Playlist { BrowseId: var browseId } && _isSignedIn() ? browseId : null;

    private async Task RemoveAsync(
        string browseId, List<Track> removed, IReadOnlyList<string?> placements, EquatableList<Track> before, int captured)
    {
        try
        {
            await _loader.Edit(browseId, [.. removed.Select(track => new PlaylistEdit.Remove(track.VideoId, track.PlaylistSetVideoId!))]);
            if (_generation == captured)
            {
                ShowUndoable(
                    CountText(removed.Count, StringKeys.RemovedFromThePlaylist, StringKeys.RemovedCountSongs),
                    StringKeys.RemoveFromPlaylistTitle,
                    RestoreStep([.. removed.Select(track => track.VideoId)], placements, prior: null));
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            RollBack(before, ex, captured);
        }
    }

    private async Task MoveAsync(string browseId, Reordering move, int captured)
    {
        try
        {
            await _loader.Edit(browseId, move.Edits);
            if (_generation == captured)
            {
                ShowUndoable(
                    CountText(move.Undo.Count, StringKeys.MovedInPlaylist, StringKeys.MovedCountSongs),
                    StringKeys.MoveInPlaylist,
                    MoveStep(move.Undo, isUndo: true));
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            RollBack(move.Previous, ex, captured);
        }
    }

    private string CountText(int count, string oneKey, string manyKey) =>
        count == 1 ? _strings.GetString(oneKey) : _strings.Plural(manyKey, count, count);

    // Rows added from Suggestions while the edit was in flight stay at the end instead of vanishing until a reload.
    private void RollBack(EquatableList<Track> before, Exception error, int captured)
    {
        if (_generation != captured)
        {
            return;
        }

        HashSet<string> known = [.. before.Select(track => track.RowKey())];
        Update(content => content with { Tracks = [.. before, .. content.Tracks.Where(track => !known.Contains(track.RowKey()))] });
        _toasts.ShowFailure(_strings.GetString(StringKeys.CouldntUpdateThePlaylist), error);
    }

    /// <summary>
    /// Undo of a removal puts the rows back; redo removes the rows that undo added, by their new <c>setVideoId</c>s.
    /// </summary>
    /// <param name="prior">The step before this one, still running: this one waits for it.</param>
    private UndoStep RestoreStep(IReadOnlyList<VideoId> videoIds, IReadOnlyList<string?> placements, Task<bool>? prior) => new(() =>
    {
        if (EditableId() is null)
        {
            return null;
        }

        Task<IReadOnlyList<AddedPlaylistRow>?> restoring = RestoreAsync(videoIds, placements, prior);
        return new UndoStep(() => EditableId() is null ? null : RestoreStep(videoIds, placements, RemoveAddedAsync(restoring)));
    });

    private async Task<IReadOnlyList<AddedPlaylistRow>?> RestoreAsync(
        IReadOnlyList<VideoId> videoIds, IReadOnlyList<string?> placements, Task<bool>? prior)
    {
        // The undo entry must be on its stack before a failure drops it.
        await Task.Yield();
        if ((prior is not null && !await prior) || EditableId() is not { } browseId)
        {
            return null;
        }

        int captured = _generation;
        try
        {
            IReadOnlyList<AddedPlaylistRow> added =
                await _loader.Edit(browseId, [.. videoIds.Select(videoId => new PlaylistEdit.Add(videoId))]);
            if (_generation != captured)
            {
                return null;
            }

            if (PlaylistUndo.RestoreMoves(added, placements) is not { } moves)
            {
                FailStep(StringKeys.CouldntUndo, error: null);
                return null;
            }

            if (moves.Count > 0)
            {
                await _loader.Edit(browseId, moves);
            }

            if (_generation != captured)
            {
                return null;
            }

            Retry();
            return added;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (_generation == captured)
            {
                FailStep(StringKeys.CouldntUndo, ex);
            }

            return null;
        }
    }

    private async Task<bool> RemoveAddedAsync(Task<IReadOnlyList<AddedPlaylistRow>?> restoring)
    {
        await Task.Yield();
        return await restoring is { } added && await SendAsync(PlaylistUndo.Removing(added), StringKeys.CouldntRedo);
    }

    private UndoStep MoveStep(IReadOnlyList<RowMove> moves, bool isUndo) => new(() =>
    {
        if (!CanEdit || EditableId() is null || State is not EntityState.Loaded { Content.Tracks: var tracks })
        {
            return null;
        }

        List<int> indexes = RowsOf(tracks, [.. moves.Select(move => move.Key)]);
        IReadOnlyList<string?> places = PlaylistUndo.Placements(indexes, SetVideoIds(tracks));
        // One row at a time, as the server applies them, in one request.
        List<PlaylistEdit> edits = [.. moves.SelectMany(move => Reorder([move.Key], move.Before)?.Edits ?? [])];
        if (edits.Count == 0)
        {
            return null;
        }

        _ = SendAsync(edits, isUndo ? StringKeys.CouldntUndo : StringKeys.CouldntRedo);
        return MoveStep([.. indexes.Zip(places, (index, before) => new RowMove(tracks[index].RowKey(), before))], !isUndo);
    });

    private UndoStep EditStep(IReadOnlyList<PlaylistEdit> edits, IReadOnlyList<PlaylistEdit> inverse, bool isUndo) => new(() =>
    {
        if (edits.Count == 0 || EditableId() is null)
        {
            return null;
        }

        _ = ResendDetailsAsync(edits, isUndo ? StringKeys.CouldntUndo : StringKeys.CouldntRedo);
        return EditStep(inverse, edits, !isUndo);
    });

    private async Task ResendDetailsAsync(IReadOnlyList<PlaylistEdit> edits, string failureKey)
    {
        if (await SendAsync(edits, failureKey))
        {
            _onLibraryChange(new LibraryChange.PlaylistDetails());
        }
    }

    private async Task<bool> SendAsync(IReadOnlyList<PlaylistEdit> edits, string failureKey)
    {
        await Task.Yield();
        if (EditableId() is not { } browseId)
        {
            return false;
        }

        int captured = _generation;
        try
        {
            await _loader.Edit(browseId, edits);
            if (_generation != captured)
            {
                return false;
            }

            Retry();
            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (_generation == captured)
            {
                FailStep(failureKey, ex);
            }

            return false;
        }
    }

    // The page reloads, so older entries would point at rows that may have changed: they go too.
    // An ended session is not reloaded: the identity change does that.
    private void FailStep(string messageKey, Exception? error)
    {
        _toasts.DropUndo(this);
        _toasts.ShowFailure(_strings.GetString(messageKey), error);
        if (error?.GetRemoteFailure() != RemoteFailure.SessionEnded)
        {
            Retry();
        }
    }

    private void ShowUndoable(string message, string nameKey, UndoStep step)
    {
        if (IsOnScreen)
        {
            _toasts.Show(message, _strings.GetString(nameKey), this, step);
        }
        else
        {
            _toasts.Show(message);
        }
    }

    /// <summary>
    /// The rows named by <paramref name="keys"/> become one block in list order in front of the first row from
    /// <paramref name="beforeKey"/> on that is not moving. <see langword="null"/> when nothing is loaded to move,
    /// the target is not there, or nothing would move.
    /// </summary>
    private Reordering? Reorder(IReadOnlyList<string> keys, string? beforeKey)
    {
        if (State is not EntityState.Loaded { Content.Tracks: var tracks })
        {
            return null;
        }

        List<int> indexes = RowsOf(tracks, [.. keys]);
        if (indexes.Count == 0)
        {
            return null;
        }

        HashSet<int> movingIndexes = [.. indexes];
        int anchorIndex = tracks.Count;
        if (beforeKey is not null)
        {
            anchorIndex = 0;
            while (anchorIndex < tracks.Count && tracks[anchorIndex].RowKey() != beforeKey)
            {
                anchorIndex++;
            }

            if (anchorIndex == tracks.Count)
            {
                return null;
            }

            while (movingIndexes.Contains(anchorIndex))
            {
                anchorIndex++;
            }
        }

        List<Track> moving = [.. indexes.Select(index => tracks[index])];
        EquatableList<Track> reordered =
        [
            .. Enumerable.Range(0, anchorIndex).Where(i => !movingIndexes.Contains(i)).Select(i => tracks[i]),
            .. moving,
            .. Enumerable.Range(anchorIndex, tracks.Count - anchorIndex).Where(i => !movingIndexes.Contains(i)).Select(i => tracks[i]),
        ];
        if (reordered == tracks)
        {
            return null;
        }

        string? anchor = anchorIndex < tracks.Count ? tracks[anchorIndex].RowKey() : null;
        IReadOnlyList<string?> places = PlaylistUndo.Placements(indexes, SetVideoIds(tracks));
        SetTracks(reordered);
        return new Reordering(
            [.. moving.Select(track => new PlaylistEdit.Move(track.PlaylistSetVideoId!, anchor))],
            tracks,
            [.. moving.Zip(places, (track, before) => new RowMove(track.RowKey(), before))]);
    }

    private void SetTracks(EquatableList<Track> tracks) => Update(content => content with { Tracks = tracks });
}
