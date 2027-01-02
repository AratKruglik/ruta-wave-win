using RutaWave.AppSettings;
using RutaWave.Music.Catalog;
using RutaWave.Presentation.Navigation;

namespace RutaWave.Presentation.Browse;

/// <summary>
/// The pages of the current identity, kept so that coming back does not load them again. Used on the UI thread.
/// Search, the entity pages and the library join in rows 4.8 to 4.10.
/// </summary>
public sealed class BrowseStore
{
    private readonly BrowseLoader _loader;
    private readonly Preferences _preferences;
    private readonly Dictionary<Route, BrowseViewModel> _routeModels = [];

    public BrowseStore(BrowseLoader loader, Preferences preferences)
    {
        _loader = loader;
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

    /// <summary>Called when the content identity changes: every model, continuation token and cached page is dropped.</summary>
    public void Reset()
    {
        foreach (BrowseViewModel model in Models)
        {
            model.CancelInFlight();
        }

        _routeModels.Clear();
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
