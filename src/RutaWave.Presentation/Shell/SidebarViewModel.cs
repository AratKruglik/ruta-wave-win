using CommunityToolkit.Mvvm.ComponentModel;
using RutaWave.Music.Catalog;
using RutaWave.Music.Library;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Library;
using RutaWave.Presentation.Localization;
using RutaWave.Presentation.Navigation;
using RutaWave.Presentation.NowPlaying;

namespace RutaWave.Presentation.Shell;

/// <summary>The user's playlists in the sidebar and the changes to them. Port of the macOS <c>SidebarModel</c>; used on the UI thread.</summary>
public sealed class SidebarViewModel(SidebarLoader loader, Func<bool> isSignedIn, ToastCenter toasts, IStrings strings) : ObservableObject
{
    private static readonly string[] NeverOwnedPrefixes = ["VLRDCLAK", "VLOLAK5uy", "VLRD"];

    private readonly Dictionary<string, bool> _ownership = [];

    /// <summary>Newest first. Kept until the server list contains the id, so a lagging answer cannot drop a row that was just added.</summary>
    private readonly List<Playlist> _pendingInserts = [];
    private readonly HashSet<string> _pendingRemovals = [];
    private readonly Dictionary<string, Task<Exception?>> _resolving = [];
    private EquatableList<Playlist> _serverList = [];
    private int _generation;

    public SidebarState State
    {
        get;
        private set => SetProperty(ref field, value);
    } = new SidebarState.Loading();

    /// <summary>
    /// The account a request started under. On an account change <see cref="ToastCenter.Reset"/> runs before <see cref="Reset"/>,
    /// so the generation alone misses the requests that end in between.
    /// </summary>
    private readonly record struct Account(int Generation, int Epoch);

    private Account Current => new(_generation, toasts.Epoch);

    /// <summary>Never throws; a failed refresh keeps the list.</summary>
    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        int captured = _generation;
        if (!isSignedIn())
        {
            _serverList = [];
            State = new SidebarState.Loaded([]);
            return;
        }

        if (State is not SidebarState.Loaded)
        {
            State = new SidebarState.Loading();
        }

        try
        {
            EquatableList<Playlist> list = await loader.Playlists(cancellationToken);
            if (cancellationToken.IsCancellationRequested || _generation != captured)
            {
                return;
            }

            _serverList = list;
            HashSet<string> ids = [.. list.Select(playlist => playlist.BrowseId)];
            _pendingInserts.RemoveAll(playlist => ids.Contains(playlist.BrowseId));
            _pendingRemovals.IntersectWith(ids);
            Publish();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (!cancellationToken.IsCancellationRequested && _generation == captured && State is not SidebarState.Loaded)
            {
                State = new SidebarState.Failed();
            }
        }
    }

    /// <summary>Called when the content identity changes: nothing of the old account survives.</summary>
    public void Reset()
    {
        _generation++;
        _serverList = [];
        _pendingInserts.Clear();
        _pendingRemovals.Clear();
        _resolving.Clear();
        _ownership.Clear();
        State = new SidebarState.Loading();
    }

    /// <summary>A playlist saved or unsaved from its page.</summary>
    public void ApplyLibraryChange(Playlist playlist, bool isSaved)
    {
        ArgumentNullException.ThrowIfNull(playlist);
        _pendingInserts.RemoveAll(pending => pending.BrowseId == playlist.BrowseId);
        if (isSaved)
        {
            _pendingRemovals.Remove(playlist.BrowseId);
            _pendingInserts.Insert(0, playlist);
        }
        else
        {
            _pendingRemovals.Add(playlist.BrowseId);
        }

        PublishIfLoaded();
    }

    public async Task<PlaylistCreation> CreateAsync(NewPlaylistDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (!isSignedIn())
        {
            return new PlaylistCreation.Failed();
        }

        Account captured = Current;
        try
        {
            PlaylistId id = await loader.Create(draft);
            if (Current != captured)
            {
                return new PlaylistCreation.Discarded();
            }

            string browseId = "VL" + id.RawValue;
            _ownership[browseId] = true;
            _pendingRemovals.Remove(browseId);
            _pendingInserts.Insert(0, new Playlist(browseId, draft.Title.Trim()));
            PublishIfLoaded();
            return new PlaylistCreation.Created(browseId);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            RemoteFailure failure = ex.GetRemoteFailure();
            return !CanReport(ex, captured) || failure == RemoteFailure.SessionEnded ? new PlaylistCreation.Discarded()
                : failure.IsOutcomeUnknown() ? new PlaylistCreation.MayExist()
                : new PlaylistCreation.Failed();
        }
    }

    /// <summary>Adds songs to one of the user's playlists. The server refuses a playlist the user does not own, which shows as an error toast.</summary>
    public async Task AddAsync(IReadOnlyList<VideoId> videoIds, string browseId)
    {
        ArgumentNullException.ThrowIfNull(videoIds);
        if (videoIds.Count == 0 || !isSignedIn())
        {
            return;
        }

        Account captured = Current;
        string title = TitleOf(browseId);
        try
        {
            IReadOnlyList<AddedPlaylistRow> added = await loader.Edit(browseId, Adding(videoIds));
            if (Current != captured)
            {
                return;
            }

            _ownership[browseId] = true;
            if (added.Count == 0)
            {
                toasts.Show(strings.Format(StringKeys.AlreadyInValue, title));
                return;
            }

            toasts.Show(
                strings.Format(StringKeys.AddedToValue, title),
                strings.GetString(StringKeys.AddToPlaylist),
                this,
                AddStep(Task.FromResult<IReadOnlyList<AddedPlaylistRow>?>(added), videoIds, browseId, captured));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (CanReport(ex, captured))
            {
                toasts.ShowFailure(strings.Format(StringKeys.CouldntAddToValue, title), ex);
            }
        }
    }

    public Task<bool> DeleteAsync(string browseId) => RemoveAsync(browseId, loader.Delete);

    public Task<bool> RemoveFromLibraryAsync(string browseId) => RemoveAsync(browseId, loader.RemoveFromLibrary);

    /// <summary>
    /// <see langword="null"/> while unknown. Liked music has no ownership question; editorial, album and radio lists are never owned.
    /// </summary>
    public bool? OwnershipOf(string browseId)
    {
        ArgumentNullException.ThrowIfNull(browseId);
        return browseId == Route.LikedMusicBrowseId ? null
            : NeverOwnedPrefixes.Any(prefix => browseId.StartsWith(prefix, StringComparison.Ordinal)) ? false
            : _ownership.TryGetValue(browseId, out bool isOwned) ? isOwned
            : null;
    }

    /// <summary>True only once the list has loaded and holds the playlist.</summary>
    public bool Lists(string browseId) =>
        State is SidebarState.Loaded { Playlists: var playlists } && playlists.Any(playlist => playlist.BrowseId == browseId);

    /// <summary>The playlists of the add-to-playlist flyout whose title holds <paramref name="query"/>.</summary>
    public IReadOnlyList<Playlist> PlaylistsToAddTo(string query)
    {
        string needle = query.Trim();
        return State is SidebarState.Loaded { Playlists: var playlists }
            ?
            [
                .. playlists.Where(playlist => playlist.BrowseId != Route.LikedMusicBrowseId && OwnershipOf(playlist.BrowseId) != false
                    && playlist.Title.Contains(needle, StringComparison.CurrentCultureIgnoreCase)),
            ]
            : [];
    }

    /// <summary>The songs a playlist takes from a drop; none when it is known to be someone else's. Liked music likes them.</summary>
    public IReadOnlyList<VideoId> SongsToDrop(TrackDrag drag, string browseId)
    {
        ArgumentNullException.ThrowIfNull(drag);
        return browseId != Route.LikedMusicBrowseId && OwnershipOf(browseId) == false
            ? []
            : [.. drag.VideoIds.Select(id => VideoId.TryCreate(id, out VideoId videoId) ? videoId : (VideoId?)null).OfType<VideoId>()];
    }

    /// <summary>
    /// Returns why the lookup failed, so the caller can tell whether to say anything. A call made while the same lookup is in
    /// flight gets its answer. <see cref="OperationCanceledException"/> means the account changed meanwhile: there is nothing to report.
    /// </summary>
    public Task<Exception?> ResolveOwnershipAsync(string browseId)
    {
        if (OwnershipOf(browseId) is not null || browseId == Route.LikedMusicBrowseId || !isSignedIn())
        {
            return Task.FromResult<Exception?>(null);
        }

        if (_resolving.TryGetValue(browseId, out Task<Exception?>? running))
        {
            return running;
        }

        Task<Exception?> lookup = LookUpAsync(browseId, Current);
        if (!lookup.IsCompleted)
        {
            _resolving[browseId] = lookup;
        }

        return lookup;
    }

    /// <summary>
    /// What a removal from the keyboard asks about: <see langword="true"/> deletes the user's own playlist, <see langword="false"/>
    /// takes someone else's out of the library, <see langword="null"/> means the owner is unknown and a toast said so.
    /// </summary>
    public async Task<bool?> ResolveRemovalAsync(string browseId)
    {
        Exception? error = await ResolveOwnershipAsync(browseId);
        bool? isOwned = OwnershipOf(browseId);
        if (isOwned is null && error is not (null or OperationCanceledException))
        {
            toasts.ShowFailure(strings.GetString(StringKeys.CouldntUpdateYourLibrary), error);
        }

        return isOwned;
    }

    private async Task<Exception?> LookUpAsync(string browseId, Account captured)
    {
        try
        {
            bool isOwned = await loader.IsOwned(browseId);
            if (Current != captured)
            {
                return new OperationCanceledException();
            }

            _ownership[browseId] = isOwned;
            return null;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return CanReport(ex, captured) ? ex : new OperationCanceledException();
        }
        finally
        {
            if (_generation == captured.Generation)
            {
                _resolving.Remove(browseId);
            }
        }
    }

    /// <summary>A sign-out that failed has already bumped the epoch, but the account stays and its error must still show.</summary>
    private bool CanReport(Exception error, Account captured) =>
        Current == captured || (_generation == captured.Generation && error.GetRemoteFailure() == RemoteFailure.Unauthorized);

    private static PlaylistEdit[] Adding(IReadOnlyList<VideoId> videoIds) => [.. videoIds.Select(id => new PlaylistEdit.Add(id))];

    /// <summary>
    /// Undo removes the rows the add created; redo adds the songs again, and the undo after it removes the new rows.
    /// </summary>
    /// <param name="rows"><see langword="null"/> when the add did not go through.</param>
    /// <param name="captured">The add's account: after an identity change the step would go out as another profile.</param>
    private UndoStep AddStep(
        Task<IReadOnlyList<AddedPlaylistRow>?> rows, IReadOnlyList<VideoId> videoIds, string browseId, Account captured) => new(() =>
    {
        if (!isSignedIn() || Current != captured)
        {
            return null;
        }

        Task<bool> removal = UndoAddAsync(rows, browseId, captured);
        return new UndoStep(() => !isSignedIn() || Current != captured
            ? null
            : AddStep(RedoAddAsync(removal, videoIds, browseId, captured), videoIds, browseId, captured));
    });

    private async Task<bool> UndoAddAsync(Task<IReadOnlyList<AddedPlaylistRow>?> rows, string browseId, Account captured) =>
        await rows is { } added
        && await EditAsync(browseId, PlaylistUndo.Removing(added), StringKeys.CouldntUndo, captured) is not null;

    private async Task<IReadOnlyList<AddedPlaylistRow>?> RedoAddAsync(
        Task<bool> removal, IReadOnlyList<VideoId> videoIds, string browseId, Account captured) =>
        await removal ? await EditAsync(browseId, Adding(videoIds), StringKeys.CouldntRedo, captured) : null;

    private async Task<IReadOnlyList<AddedPlaylistRow>?> EditAsync(
        string browseId, IReadOnlyList<PlaylistEdit> edits, string failureKey, Account captured)
    {
        if (Current != captured || !isSignedIn())
        {
            return null;
        }

        try
        {
            IReadOnlyList<AddedPlaylistRow> rows = await loader.Edit(browseId, edits);
            return Current == captured ? rows : null;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (CanReport(ex, captured))
            {
                toasts.DropUndo(this);
                toasts.ShowFailure(strings.GetString(failureKey), ex);
            }

            return null;
        }
    }

    private string TitleOf(string browseId) =>
        _pendingInserts.Concat(_serverList).FirstOrDefault(playlist => playlist.BrowseId == browseId)?.Title
        ?? strings.GetString(StringKeys.ThePlaylist);

    private async Task<bool> RemoveAsync(string browseId, Func<string, Task> request)
    {
        if (!isSignedIn())
        {
            return false;
        }

        Account captured = Current;
        Playlist? previous = _pendingInserts.Find(playlist => playlist.BrowseId == browseId);
        _pendingInserts.RemoveAll(playlist => playlist.BrowseId == browseId);
        _pendingRemovals.Add(browseId);
        PublishIfLoaded();
        try
        {
            await request(browseId);
            return Current == captured;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (_generation != captured.Generation)
            {
                return false;
            }

            _pendingRemovals.Remove(browseId);
            if (previous is not null)
            {
                _pendingInserts.Insert(0, previous);
            }

            PublishIfLoaded();
            if (CanReport(ex, captured))
            {
                toasts.ShowFailure(strings.GetString(StringKeys.CouldntUpdateYourLibrary), ex);
            }

            return false;
        }
    }

    private void PublishIfLoaded()
    {
        if (State is SidebarState.Loaded)
        {
            Publish();
        }
    }

    private void Publish()
    {
        Playlist[] visible = [.. _serverList.Where(playlist => !_pendingRemovals.Contains(playlist.BrowseId))];
        HashSet<string> known = [.. visible.Select(playlist => playlist.BrowseId)];
        State = new SidebarState.Loaded(PinningLikedMusic(
            [.. _pendingInserts.Where(playlist => !known.Contains(playlist.BrowseId)), .. visible]));
    }

    private EquatableList<Playlist> PinningLikedMusic(Playlist[] playlists) =>
    [
        playlists.FirstOrDefault(playlist => playlist.BrowseId == Route.LikedMusicBrowseId)
            ?? new Playlist(Route.LikedMusicBrowseId, strings.GetString(StringKeys.LikedMusic)),
        .. playlists.Where(playlist => playlist.BrowseId != Route.LikedMusicBrowseId),
    ];
}
