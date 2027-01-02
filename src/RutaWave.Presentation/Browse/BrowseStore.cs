using RutaWave.AppSettings;
using RutaWave.Music.Catalog;
using RutaWave.Music.Library;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Entity;
using RutaWave.Presentation.Library;
using RutaWave.Presentation.Localization;
using RutaWave.Presentation.Navigation;
using RutaWave.Presentation.Search;
using RutaWave.Presentation.Shell;

namespace RutaWave.Presentation.Browse;

/// <summary>
/// The pages of the current identity, kept so that coming back does not load them again. Used on the UI thread.
/// </summary>
public sealed class BrowseStore
{
    private readonly BrowseLoader _loader;
    private readonly SearchLoader _searchLoader;
    private readonly EntityLoader _entityLoader;
    private readonly LibraryLoader _libraryLoader;
    private readonly ToastCenter _toasts;
    private readonly IStrings _strings;
    private readonly Func<bool> _isSignedIn;
    private readonly Func<string?> _pageId;
    private readonly Preferences _preferences;
    private readonly LibraryService? _ratings;
    private readonly Dictionary<Route, BrowseViewModel> _routeModels = [];
    private readonly Dictionary<Route.Search, SearchViewModel> _searchModels = [];
    private readonly Dictionary<Route, EntityViewModel> _entityModels = [];
    private readonly Dictionary<string, bool> _albumOverrides = [];

    /// <param name="pageId">The session's channel, read when the identity's models are made; <see langword="null"/> is the personal profile.</param>
    /// <param name="ratings">The ratings of this session, for the Liked music page.</param>
    public BrowseStore(
        BrowseLoader loader,
        SearchLoader searchLoader,
        EntityLoader entityLoader,
        LibraryLoader libraryLoader,
        ToastCenter toasts,
        IStrings strings,
        Func<bool> isSignedIn,
        Func<string?> pageId,
        Preferences preferences,
        LibraryService? ratings = null)
    {
        _loader = loader;
        _searchLoader = searchLoader;
        _entityLoader = entityLoader;
        _libraryLoader = libraryLoader;
        _toasts = toasts;
        _strings = strings;
        _isSignedIn = isSignedIn;
        _pageId = pageId;
        _preferences = preferences;
        _ratings = ratings;
        Home = MakeModel(new BrowseSource.Home(null));
        Explore = MakeModel(new BrowseSource.Target(BrowseTarget.Explore));
        Library = MakeLibrary();
        History = MakeHistory();
        Podcasts = new PodcastsViewModel(_libraryLoader);
    }

    /// <summary>The user's playlists changed elsewhere than in the sidebar.</summary>
    public event EventHandler<PlaylistsChangedEventArgs>? PlaylistsChanged;

    public BrowseViewModel Home { get; private set; }

    public BrowseViewModel Explore { get; private set; }

    public LibraryViewModel Library { get; private set; }

    public HistoryViewModel History { get; private set; }

    public PodcastsViewModel Podcasts { get; private set; }

    public bool IsReady { get; private set; } = true;

    /// <summary>Grows with every <see cref="Reset"/>.</summary>
    public int Generation { get; private set; }

    /// <summary>The last playlist that an open page saved or removed, for the sidebar.</summary>
    public PlaylistChange? LastPlaylistChange { get; private set; }

    /// <summary>Albums saved or removed this session, by browse id; it outranks the loaded Library section.</summary>
    public IReadOnlyDictionary<string, bool> AlbumOverrides => _albumOverrides;

    private IEnumerable<BrowseViewModel> Models => [Home, Explore, .. _routeModels.Values];

    public void SetReady(bool isReady)
    {
        IsReady = isReady;
        foreach (BrowseViewModel model in Models)
        {
            model.IsReady = isReady;
        }

        foreach (SearchViewModel model in _searchModels.Values)
        {
            model.IsReady = isReady;
        }

        foreach (EntityViewModel model in _entityModels.Values)
        {
            model.IsReady = isReady;
        }
    }

    /// <summary>A playlist deleted or removed from the library in the sidebar.</summary>
    public void PlaylistRemoved(string browseId, bool isDeleted)
    {
        if (_entityModels.TryGetValue(new Route.Playlist(browseId), out EntityViewModel? model))
        {
            model.PlaylistRemoved(isDeleted);
        }

        Library.Remove(browseId);
        LibraryChanged();
    }

    /// <summary>Reloads the Library section and the podcasts on screen after something was saved, removed, created or deleted.</summary>
    public void LibraryChanged()
    {
        Library.Invalidate();
        Podcasts.Invalidate();
    }

    /// <summary>Saves or removes the item of an album or playlist card, then keeps the sidebar, Library and open pages in step.</summary>
    public async Task SetSavedAsync(MusicItem item, bool isSaved)
    {
        if (!_isSignedIn() || SaveIdOf(item) is null)
        {
            return;
        }

        int captured = Generation;
        int epoch = _toasts.Epoch;
        switch (await SendAsync(item, isSaved, captured, epoch))
        {
            case true:
                _toasts.Show(
                    _strings.GetString(isSaved ? StringKeys.SavedToLibrary : StringKeys.RemovedFromLibrary),
                    _strings.GetString(isSaved ? StringKeys.SaveToLibraryTitle : StringKeys.RemoveFromLibraryTitle),
                    this,
                    SaveStep(item, !isSaved, isUndo: true, captured, epoch));
                break;
            case false:
                _toasts.Show(_strings.GetString(StringKeys.CouldntUpdateYourLibrary));
                break;
        }
    }

    /// <summary><see langword="null"/> for a route that is not a page of shelves.</summary>
    public BrowseViewModel? ModelFor(Route route)
    {
        if (_routeModels.TryGetValue(route, out BrowseViewModel? cached))
        {
            return cached;
        }

        return SourceOf(route) is { } source ? _routeModels[route] = MakeModel(source) : null;
    }

    /// <summary><see langword="null"/> for a route that is not a search.</summary>
    public SearchViewModel? SearchModelFor(Route route)
    {
        if (route is not Route.Search search)
        {
            return null;
        }

        if (!_searchModels.TryGetValue(search, out SearchViewModel? model))
        {
            EquatableList<Chip> chips = _searchModels.FirstOrDefault(entry => entry.Key.Query == search.Query).Value?.Chips ?? [];
            model = new SearchViewModel(search.Query, search.Filter, chips, _searchLoader, _toasts, _strings, _isSignedIn) { IsReady = IsReady };
            _searchModels[search] = model;
        }

        return model;
    }

    /// <summary><see langword="null"/> for a route that is not an album, artist, playlist or podcast.</summary>
    public EntityViewModel? EntityModelFor(Route route)
    {
        if (_entityModels.TryGetValue(route, out EntityViewModel? cached))
        {
            return cached;
        }

        EntityKind? kind = route switch
        {
            Route.Album album => new EntityKind.Album(new BrowseTarget(album.BrowseId, album.Params)),
            Route.Artist artist => new EntityKind.Artist(artist.ChannelId),
            Route.Playlist playlist => new EntityKind.Playlist(playlist.BrowseId),
            Route.Podcast podcast => new EntityKind.Podcast(podcast.BrowseId),
            _ => null,
        };
        return kind is null
            ? null
            : _entityModels[route] = new EntityViewModel(kind, _entityLoader, _isSignedIn, _toasts, _strings, _ratings, Apply)
            {
                IsReady = IsReady,
            };
    }

    /// <summary>Called when the content identity changes: every model, continuation token and cached page is dropped.</summary>
    public void Reset()
    {
        foreach (BrowseViewModel model in Models)
        {
            model.CancelInFlight();
        }

        foreach (SearchViewModel model in _searchModels.Values)
        {
            model.CancelInFlight();
        }

        foreach (EntityViewModel model in _entityModels.Values)
        {
            model.CancelInFlight();
        }

        Library.CancelInFlight();
        History.CancelInFlight();
        Podcasts.CancelInFlight();
        _routeModels.Clear();
        _searchModels.Clear();
        _entityModels.Clear();
        _albumOverrides.Clear();
        Generation++;
        LastPlaylistChange = null;
        Home = MakeModel(new BrowseSource.Home(null));
        Explore = MakeModel(new BrowseSource.Target(BrowseTarget.Explore));
        Library = MakeLibrary();
        History = MakeHistory();
        Podcasts = new PodcastsViewModel(_libraryLoader);
    }

    private void Apply(LibraryChange change)
    {
        switch (change)
        {
            case LibraryChange.Playlist playlist:
                Announce(playlist.Value, playlist.IsSaved);
                break;
            case LibraryChange.Album album:
                _albumOverrides[album.BrowseId] = album.IsSaved;
                break;
            case LibraryChange.PlaylistDetails:
                PlaylistsChanged?.Invoke(this, new PlaylistsChangedEventArgs(null));
                break;
        }

        LibraryChanged();
    }

    private void Announce(Playlist playlist, bool isSaved)
    {
        LastPlaylistChange = new PlaylistChange(playlist, isSaved, (LastPlaylistChange?.Id ?? 0) + 1);
        PlaylistsChanged?.Invoke(this, new PlaylistsChangedEventArgs(LastPlaylistChange));
    }

    /// <returns>
    /// <see langword="null"/> when there is nothing to say: the account changed while the request was in flight, or the session ended.
    /// </returns>
    private async Task<bool?> SendAsync(MusicItem item, bool isSaved, int captured, int epoch)
    {
        if (SaveIdOf(item) is not { } id)
        {
            return false;
        }

        string? albumId = (item as MusicItem.AlbumItem)?.Value.BrowseId;
        bool? previous = albumId is not null && _albumOverrides.TryGetValue(albumId, out bool known) ? known : null;
        SetOverride(albumId, isSaved);
        try
        {
            await _entityLoader.Save(id, isSaved);
            if (Generation != captured || _toasts.Epoch != epoch)
            {
                return null;
            }

            Propagate(item, id, isSaved);
            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // A sign-out that failed has already bumped the epoch, and this error must still show.
            RemoteFailure failure = ex.GetRemoteFailure();
            bool isRejected = failure is RemoteFailure.Unauthorized or RemoteFailure.SessionEnded;
            if (Generation != captured || (_toasts.Epoch != epoch && !isRejected))
            {
                return null;
            }

            SetOverride(albumId, previous);
            return failure == RemoteFailure.SessionEnded ? null : false;
        }
    }

    private void SetOverride(string? albumId, bool? isSaved)
    {
        if (albumId is null)
        {
            return;
        }

        if (isSaved is { } value)
        {
            _albumOverrides[albumId] = value;
        }
        else
        {
            _albumOverrides.Remove(albumId);
        }
    }

    private void Propagate(MusicItem item, string id, bool isSaved)
    {
        if (item is MusicItem.PlaylistItem { Value: var playlist })
        {
            Announce(playlist, isSaved);
        }

        if (!isSaved)
        {
            Library.Remove(LibraryItems.Key(item));
        }

        LibraryChanged();
        foreach (EntityViewModel model in _entityModels.Values.Where(model => model.SaveId == id))
        {
            model.LibraryChanged(isSaved);
        }
    }

    private UndoStep SaveStep(MusicItem item, bool isSaved, bool isUndo, int captured, int epoch) => new(() =>
    {
        if (!_isSignedIn() || Generation != captured || _toasts.Epoch != epoch)
        {
            return null;
        }

        _ = ResendAsync(item, isSaved, isUndo, captured, epoch);
        return SaveStep(item, !isSaved, !isUndo, captured, epoch);
    });

    private async Task ResendAsync(MusicItem item, bool isSaved, bool isUndo, int captured, int epoch)
    {
        if (await SendAsync(item, isSaved, captured, epoch) == false)
        {
            _toasts.DropUndo(this);
            _toasts.Show(_strings.GetString(isUndo ? StringKeys.CouldntUndo : StringKeys.CouldntRedo));
        }
    }

    private static string? SaveIdOf(MusicItem item) => item switch
    {
        MusicItem.AlbumItem { Value: var album } => album.PlayTarget?.PlaylistId?.RawValue,
        MusicItem.PlaylistItem { Value.BrowseId: var browseId } =>
            browseId.StartsWith("VL", StringComparison.Ordinal) ? browseId[2..] : browseId,
        _ => null,
    };

    private LibraryViewModel MakeLibrary() => new(_libraryLoader, _preferences, _strings);

    private HistoryViewModel MakeHistory() => new(_libraryLoader, _toasts, _strings, _pageId());

    private BrowseViewModel MakeModel(BrowseSource source) => new(source, _loader, _preferences) { IsReady = IsReady };

    private BrowseSource? SourceOf(Route route) => route switch
    {
        Route.Explore { Page: ExploreRoute.NewReleases } => new BrowseSource.Target(BrowseTarget.NewReleases),
        Route.Explore { Page: ExploreRoute.Moods } => new BrowseSource.Target(BrowseTarget.MoodsAndGenres),
        Route.Explore { Page: ExploreRoute.Mood mood } =>
            new BrowseSource.Target(new BrowseTarget(BrowseRouting.MoodCategoryId, mood.Params)),
        Route.Explore { Page: ExploreRoute.Charts } =>
            BrowseViewModel.ChartsSource(_preferences, BrowseViewModel.CurrentRegion),
        Route.More more => new BrowseSource.Target(new BrowseTarget(more.BrowseId, more.Params)),
        _ => null,
    };
}
