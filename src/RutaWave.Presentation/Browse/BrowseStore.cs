using RutaWave.AppSettings;
using RutaWave.Music.Catalog;
using RutaWave.Music.Library;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Entity;
using RutaWave.Presentation.Localization;
using RutaWave.Presentation.Navigation;
using RutaWave.Presentation.Search;
using RutaWave.Presentation.Shell;

namespace RutaWave.Presentation.Browse;

/// <summary>
/// The pages of the current identity, kept so that coming back does not load them again. Used on the UI thread.
/// The library joins in row 4.10.
/// </summary>
public sealed class BrowseStore
{
    private readonly BrowseLoader _loader;
    private readonly SearchLoader _searchLoader;
    private readonly EntityLoader _entityLoader;
    private readonly ToastCenter _toasts;
    private readonly IStrings _strings;
    private readonly Func<bool> _isSignedIn;
    private readonly Preferences _preferences;
    private readonly LibraryService? _library;
    private readonly Dictionary<Route, BrowseViewModel> _routeModels = [];
    private readonly Dictionary<Route.Search, SearchViewModel> _searchModels = [];
    private readonly Dictionary<Route, EntityViewModel> _entityModels = [];

    /// <param name="library">The ratings of this session, for the Liked music page.</param>
    public BrowseStore(
        BrowseLoader loader,
        SearchLoader searchLoader,
        EntityLoader entityLoader,
        ToastCenter toasts,
        IStrings strings,
        Func<bool> isSignedIn,
        Preferences preferences,
        LibraryService? library = null)
    {
        _loader = loader;
        _searchLoader = searchLoader;
        _entityLoader = entityLoader;
        _toasts = toasts;
        _strings = strings;
        _isSignedIn = isSignedIn;
        _preferences = preferences;
        _library = library;
        Home = MakeModel(new BrowseSource.Home(null));
        Explore = MakeModel(new BrowseSource.Target(BrowseTarget.Explore));
    }

    public BrowseViewModel Home { get; private set; }

    public BrowseViewModel Explore { get; private set; }

    public bool IsReady { get; private set; } = true;

    /// <summary>Grows with every <see cref="Reset"/>.</summary>
    public int Generation { get; private set; }

    /// <summary>The last playlist that an open page saved or removed, for the sidebar.</summary>
    public PlaylistChange? LastPlaylistChange { get; private set; }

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
            : _entityModels[route] = new EntityViewModel(kind, _entityLoader, _isSignedIn, _toasts, _strings, _library, Apply)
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

        _routeModels.Clear();
        _searchModels.Clear();
        _entityModels.Clear();
        Generation++;
        LastPlaylistChange = null;
        Home = MakeModel(new BrowseSource.Home(null));
        Explore = MakeModel(new BrowseSource.Target(BrowseTarget.Explore));
    }

    private void Apply(LibraryChange change)
    {
        if (change is LibraryChange.Playlist playlist)
        {
            LastPlaylistChange = new PlaylistChange(playlist.Value, playlist.IsSaved, (LastPlaylistChange?.Id ?? 0) + 1);
        }
    }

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
