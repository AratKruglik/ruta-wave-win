using RutaWave.AppSettings;
using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Localization;
using RutaWave.Presentation.Navigation;
using RutaWave.Presentation.Search;
using RutaWave.Presentation.Shell;

namespace RutaWave.Presentation.Browse;

/// <summary>
/// The pages of the current identity, kept so that coming back does not load them again. Used on the UI thread.
/// The entity pages and the library join in rows 4.9 and 4.10.
/// </summary>
public sealed class BrowseStore
{
    private readonly BrowseLoader _loader;
    private readonly SearchLoader _searchLoader;
    private readonly ToastCenter _toasts;
    private readonly IStrings _strings;
    private readonly Func<bool> _isSignedIn;
    private readonly Preferences _preferences;
    private readonly Dictionary<Route, BrowseViewModel> _routeModels = [];
    private readonly Dictionary<Route.Search, SearchViewModel> _searchModels = [];

    public BrowseStore(
        BrowseLoader loader, SearchLoader searchLoader, ToastCenter toasts, IStrings strings, Func<bool> isSignedIn, Preferences preferences)
    {
        _loader = loader;
        _searchLoader = searchLoader;
        _toasts = toasts;
        _strings = strings;
        _isSignedIn = isSignedIn;
        _preferences = preferences;
        Home = MakeModel(new BrowseSource.Home(null));
        Explore = MakeModel(new BrowseSource.Target(BrowseTarget.Explore));
    }

    public BrowseViewModel Home { get; private set; }

    public BrowseViewModel Explore { get; private set; }

    public bool IsReady { get; private set; } = true;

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

        _routeModels.Clear();
        _searchModels.Clear();
        Home = MakeModel(new BrowseSource.Home(null));
        Explore = MakeModel(new BrowseSource.Target(BrowseTarget.Explore));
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
