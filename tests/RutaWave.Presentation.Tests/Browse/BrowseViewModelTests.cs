using RutaWave.AppSettings;
using RutaWave.Music.Catalog;
using RutaWave.Music.Tests.Library;
using RutaWave.Presentation.Browse;
using RutaWave.Presentation.Navigation;
using RutaWave.Presentation.Shell;
using RutaWave.Presentation.Tests.Entity;
using RutaWave.Presentation.Tests.Library;
using RutaWave.Presentation.Tests.Localization;
using RutaWave.Presentation.Tests.Search;
using Xunit;
using static RutaWave.Presentation.Tests.Browse.BrowseTestPages;

namespace RutaWave.Presentation.Tests.Browse;

/// <summary>Port of the macOS <c>BrowseModelTests</c>; answers wait on task sources where those tests sleep.</summary>
public sealed class BrowseViewModelTests : IDisposable
{
    private static readonly Chip Relax = new("Relax", new BrowseTarget("FEmusic_home", "p1"));

    private readonly SingleThreadedContext _context = SingleThreadedContext.Install();
    private readonly BrowseTestPages _calls = new();

    public void Dispose() => _context.Dispose();

    private static BrowseViewModel Make(BrowseLoader loader, BrowseSource? source = null) =>
        new(source ?? new BrowseSource.Home(null), loader, new Preferences(new InMemorySettingsStore()));

    private static Task<ChartsPage> Loads(string[] titles, string? next = null, params Chip[] chips) =>
        Task.FromResult(Page(titles, next, chips));

    private static HttpRequestException Failure() => new HttpRequestException();

    private static string?[] Titles(BrowseViewModel model) =>
        model.State is BrowseState.Loaded { Content.Shelves: var shelves } ? [.. shelves.Select(shelf => shelf.Title)] : [];

    private static BrowsePaging? Paging(BrowseViewModel model) =>
        model.State is BrowseState.Loaded { Content.Paging: var paging } ? paging : null;

    private void Load(BrowseViewModel model)
    {
        Task load = model.LoadAsync(cancellationToken: TestContext.Current.CancellationToken);
        _context.Drain();
        Assert.True(load.IsCompletedSuccessfully);
    }

    private void LoadMore(BrowseViewModel model)
    {
        model.LoadMore();
        _context.Drain();
    }

    [Fact]
    public void SecondLoadWithTheSameKeyMakesNoRequest()
    {
        BrowseViewModel model = Make(_calls.Loader(_ => Loads(["a"])));
        Load(model);
        Load(model);
        Assert.Single(_calls.Sources);
        Assert.Equal(["a"], Titles(model));
    }

    [Fact]
    public void PagesThroughContinuationsAndFinishes()
    {
        BrowseViewModel model = Make(_calls.Loader(
            _ => Loads(["a"], "t1"),
            token => Task.FromResult(token == "t1" ? More(["b"], "t2") : More(["c"]))));
        Load(model);
        Assert.Equal(BrowsePaging.Idle, Paging(model));
        LoadMore(model);
        Assert.Equal(BrowsePaging.Idle, Paging(model));
        Assert.Equal(["a", "b"], Titles(model));
        LoadMore(model);
        Assert.Equal(BrowsePaging.Done, Paging(model));
        Assert.Equal(["a", "b", "c"], Titles(model));
        Assert.Equal(["t1", "t2"], _calls.Tokens);
    }

    [Fact]
    public void OnlyOneContinuationRequestIsInFlight()
    {
        TaskCompletionSource<Page<Shelf>> answer = new();
        BrowseViewModel model = Make(_calls.Loader(_ => Loads(["a"], "t1"), _ => answer.Task));
        Load(model);
        model.LoadMore();
        model.LoadMore();
        Assert.Equal(BrowsePaging.Loading, Paging(model));
        answer.SetResult(More(["b"]));
        _context.Drain();
        Assert.Equal(BrowsePaging.Done, Paging(model));
        Assert.Equal(["t1"], _calls.Tokens);
    }

    [Fact]
    public void PartErrorKeepsShelvesAndRetryAppends()
    {
        BrowseViewModel model = Make(_calls.Loader(
            _ => Loads(["a"], "t1"),
            _ => _calls.Tokens.Count == 1 ? throw Failure() : Task.FromResult(More(["b"]))));
        Load(model);
        LoadMore(model);
        Assert.Equal(BrowsePaging.Failed, Paging(model));
        Assert.Equal(["a"], Titles(model));
        model.RetryMore();
        _context.Drain();
        Assert.Equal(BrowsePaging.Done, Paging(model));
        Assert.Equal(["a", "b"], Titles(model));
    }

    [Fact]
    public void PageErrorThenRetryLoads()
    {
        BrowseViewModel model = Make(_calls.Loader(_ => _calls.Sources.Count == 1 ? throw Failure() : Loads(["a"])));
        Load(model);
        Assert.IsType<BrowseState.Failed>(model.State);
        model.Retry();
        Load(model);
        Assert.Equal(["a"], Titles(model));
    }

    [Fact]
    public void ReconnectReloadsAFailedPage()
    {
        BrowseViewModel model = Make(_calls.Loader(_ => _calls.Sources.Count == 1 ? throw Failure() : Loads(["a"])));
        Load(model);
        BrowseLoadKey before = model.LoadKey;
        model.ReloadIfFailed();
        Assert.NotEqual(before, model.LoadKey);
        Load(model);
        Assert.Equal(["a"], Titles(model));
    }

    [Fact]
    public void ReconnectResetsFailedPagingWithoutRequesting()
    {
        BrowseViewModel model = Make(_calls.Loader(_ => Loads(["a"], "t1"), _ => throw Failure()));
        Load(model);
        LoadMore(model);
        Assert.Equal(BrowsePaging.Failed, Paging(model));
        model.ReloadIfFailed();
        Assert.Equal(BrowsePaging.Idle, Paging(model));
        Assert.Single(_calls.Tokens);
    }

    [Fact]
    public void FailedRefreshKeepsContentAndReconnectReloads()
    {
        BrowseViewModel model = Make(
            _calls.Loader(_ => _calls.Sources.Count > 1 ? throw Failure() : Loads(["a"])), new BrowseSource.Charts("US"));
        Load(model);
        model.SelectCountry("DE");
        Load(model);
        Assert.Equal(["a"], Titles(model));
        BrowseLoadKey before = model.LoadKey;
        model.ReloadIfFailed();
        Assert.NotEqual(before, model.LoadKey);
    }

    [Fact]
    public void NoShelvesIsEmpty()
    {
        BrowseViewModel model = Make(_calls.Loader(_ => Loads([])));
        Load(model);
        Assert.IsType<BrowseState.Empty>(model.State);
    }

    [Fact]
    public void ChipSelectsAndDeselects()
    {
        BrowseViewModel model = Make(_calls.Loader(source => source is BrowseSource.Home { ChipParams: not null }
            ? Loads(["x"], null, Relax with { IsSelected = true })
            : Loads(["a"], null, Relax)));
        Load(model);
        model.SelectChip(Relax);
        Assert.IsType<BrowseState.Loading>(model.State);
        Load(model);
        Assert.Equal(new BrowseSource.Home("p1"), model.Source);
        BrowseState.Loaded loaded = Assert.IsType<BrowseState.Loaded>(model.State);
        model.SelectChip(loaded.Content.Chips[0]);
        Assert.Equal(new BrowseSource.Home(null), model.Source);
        Load(model);
        Assert.Equal<BrowseSource>([new BrowseSource.Home(null), new BrowseSource.Home("p1"), new BrowseSource.Home(null)], _calls.Sources);
    }

    [Fact]
    public void StaleContinuationAfterAChipSwitchIsDropped()
    {
        TaskCompletionSource<Page<Shelf>> late = new();
        BrowseViewModel model = Make(_calls.Loader(
            source => source is BrowseSource.Home { ChipParams: not null } ? Loads(["x"]) : Loads(["a"], "t1", Relax), _ => late.Task));
        Load(model);
        model.LoadMore();
        model.SelectChip(Relax);
        Load(model);
        late.SetResult(More(["late"]));
        _context.Drain();
        Assert.Equal(["x"], Titles(model));
    }

    [Theory]
    [InlineData("b", "t1", new[] { "a", "b" })]
    [InlineData("a", "t2", new[] { "a" })]
    [InlineData(null, "t2", new[] { "a" })]
    public void RepeatedTokenOrDuplicateShelvesStopPaging(string? title, string next, string[] expected)
    {
        BrowseViewModel model = Make(_calls.Loader(
            _ => Loads(["a"], "t1"), _ => Task.FromResult(More(title is null ? [] : [title], next))));
        Load(model);
        LoadMore(model);
        Assert.Equal(BrowsePaging.Done, Paging(model));
        Assert.Equal(expected, Titles(model));
    }

    [Fact]
    public void GuestDoesNotLoadBeforeTheGateOpens()
    {
        BrowseViewModel model = Make(_calls.Loader(_ => Loads(["a"])));
        model.IsReady = false;
        Load(model);
        Assert.Empty(_calls.Sources);
        model.IsReady = true;
        Load(model);
        Assert.Equal(["a"], Titles(model));
    }

    [Fact]
    public void StoreResetReplacesEveryModelAndKeepsTheGate()
    {
        BrowseStore store = new(
            _calls.Loader(_ => Loads(["a"])),
            SearchTestLoader.Stub,
            EntityPages.Stub,
            LibraryTestLoader.Stub,
            new ToastCenter(),
            DictionaryStrings.FromResw("en-US"),
            () => false,
            () => null,
            new Preferences(new InMemorySettingsStore()));
        store.SetReady(false);
        BrowseViewModel oldHome = store.Home;
        Route route = new Route.Explore(new ExploreRoute.NewReleases());
        BrowseViewModel? cached = store.ModelFor(route);
        Assert.Same(cached, store.ModelFor(route));
        store.Reset();
        Assert.NotSame(oldHome, store.Home);
        Assert.NotSame(cached, store.ModelFor(route));
        Assert.False(store.Home.IsReady);
        Assert.Null(store.ModelFor(new Route.Album("MPREb1")));
    }

    // ---- Windows: the page drives the loads ----

    [Fact]
    public void AnAnswerWaitsForThePushAnimation()
    {
        TaskCompletionSource pushEnd = new();
        BrowseViewModel model = Make(_calls.Loader(_ => Loads(["a"])));
        Task load = model.LoadAsync(pushEnd.Task, TestContext.Current.CancellationToken);
        _context.Drain();
        Assert.IsType<BrowseState.Loading>(model.State);
        pushEnd.SetResult();
        _context.Drain();
        Assert.True(load.IsCompleted);
        Assert.Equal(["a"], Titles(model));
    }

    [Fact]
    public void APageLeftWhileLoadingLoadsWhenShownAgain()
    {
        TaskCompletionSource<ChartsPage> first = new();
        BrowseViewModel model = Make(_calls.Loader(_ => _calls.Sources.Count == 1 ? first.Task : Loads(["b"])));
        using CancellationTokenSource left = new();
        _ = model.LoadAsync(cancellationToken: left.Token);
        left.Cancel();
        first.SetResult(Page(["a"]));
        _context.Drain();
        Assert.IsType<BrowseState.Loading>(model.State);
        Load(model);
        Assert.Equal(["b"], Titles(model));
    }

    [Fact]
    public void AChipAnnouncesTheNewPageAfterTheOldOneIsGone()
    {
        BrowseViewModel model = Make(_calls.Loader(_ => Loads(["a"], null, Relax)));
        Load(model);
        BrowseState? seen = null;
        model.PropertyChanged += (_, e) => seen = e.PropertyName == nameof(BrowseViewModel.LoadKey) ? model.State : seen;
        model.SelectChip(Relax);
        Assert.IsType<BrowseState.Loading>(seen);
    }
}
