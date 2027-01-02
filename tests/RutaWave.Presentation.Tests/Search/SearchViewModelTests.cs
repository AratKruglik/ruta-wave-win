using RutaWave.AppSettings;
using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;
using RutaWave.Music.Tests.Library;
using RutaWave.Presentation.Browse;
using RutaWave.Presentation.Localization;
using RutaWave.Presentation.Navigation;
using RutaWave.Presentation.Search;
using RutaWave.Presentation.Shell;
using RutaWave.Presentation.Tests.Entity;
using RutaWave.Presentation.Tests.Library;
using RutaWave.Presentation.Tests.Localization;
using Xunit;

namespace RutaWave.Presentation.Tests.Search;

/// <summary>Port of the macOS <c>SearchModelTests</c>; answers wait on task sources where those tests sleep.</summary>
public sealed class SearchViewModelTests : IDisposable
{
    private static readonly DictionaryStrings Strings = DictionaryStrings.FromResw("en-US");

    private static readonly EquatableList<Chip> AllChips =
    [
        new Chip("Songs", SearchParams: "EgWKAQIIAWoKEAkQBRAKEAMQBA%3D%3D"),
        new Chip("Videos", SearchParams: "EgWKAQIQAWoKEAkQBRAKEAMQBA%3D%3D"),
        new Chip("Albums", SearchParams: "EgWKAQIYAWoKEAkQBRAKEAMQBA%3D%3D"),
        new Chip("Community playlists", SearchParams: "EgeKAQQoAEABagoQCRAFEAoQAxAE"),
        new Chip("Artists", SearchParams: "EgWKAQIgAWoKEAkQBRAKEAMQBA%3D%3D"),
        new Chip("Featured playlists", SearchParams: "EgeKAQQoADgBagoQCRAFEAoQAxAE"),
    ];

    private static readonly EquatableList<Chip> SongsSelected = [new Chip("Songs", SearchParams: "EgWKAQII", IsSelected: true)];

    private readonly SingleThreadedContext _context = SingleThreadedContext.Install();
    private readonly ToastCenter _toasts = new();
    private readonly List<string> _searches = [];
    private readonly List<string> _tokens = [];
    private readonly List<(string Channel, bool IsSubscribed)> _subscriptions = [];

    public void Dispose() => _context.Dispose();

    private static InvalidOperationException Failure() => new();

    private static MusicItem.TrackItem Song(string id) => new MusicItem.TrackItem(new Track(VideoId.Create(id), id));

    private static MusicItem.TrackItem Video(string id) => new MusicItem.TrackItem(new Track(VideoId.Create(id), id, IsVideo: true));

    private static MusicItem.AlbumItem Album(string id) => new MusicItem.AlbumItem(new Album(id, id));

    private static MusicItem.ArtistItem Artist(string id) => new MusicItem.ArtistItem(new Artist(id, id));

    private static MusicItem.ArtistItem Channel(bool? isSubscribed = null, string? channelId = null) => new MusicItem.ArtistItem(
        new Artist("UCpage", "a", IsSubscribed: isSubscribed, ChannelId: channelId is null ? null : ChannelId.Create(channelId)));

    private static MusicItem.PlaylistItem Playlist(string id) => new MusicItem.PlaylistItem(new Playlist(id, id));

    private static MusicItem.LinkItem Link(string id) => new MusicItem.LinkItem(new NavigationLink(id, new BrowseTarget(id)));

    private static Task<SearchResults> Results(
        MusicItem[] items, MusicItem? top = null, EquatableList<Chip> chips = default, string? next = null) =>
        Task.FromResult(new SearchResults(chips, top, new Page<MusicItem>([.. items], next), null));

    private static SearchResults OneSong() => new([], null, new Page<MusicItem>([Song("a")], null), null);

    private static Task<Page<MusicItem>> More(MusicItem[] items, string? next = null) =>
        Task.FromResult(new Page<MusicItem>([.. items], next));

    private SearchLoader Loader(
        Func<string, string?, Task<SearchResults>> search, Func<string, Task<Page<MusicItem>>>? more = null, Func<Task>? subscribe = null) => new(
        (_, _) => Task.FromResult(new SearchSuggestions()),
        (query, filter, _) =>
        {
            _searches.Add(query);
            return search(query, filter);
        },
        (token, _) =>
        {
            _tokens.Add(token);
            return more is null ? More([]) : more(token);
        },
        (_, _) => Task.CompletedTask,
        (channel, isSubscribed) =>
        {
            _subscriptions.Add((channel.RawValue, isSubscribed));
            return subscribe is null ? Task.CompletedTask : subscribe();
        });

    private SearchViewModel Make(SearchLoader loader, string? filter = null, EquatableList<Chip> chips = default, bool isSignedIn = false) =>
        new("q", filter, chips, loader, _toasts, Strings, () => isSignedIn);

    private void Load(SearchViewModel model)
    {
        Task load = model.LoadAsync(cancellationToken: TestContext.Current.CancellationToken);
        _context.Drain();
        Assert.True(load.IsCompletedSuccessfully);
    }

    private static SearchContent Content(SearchViewModel model) => Assert.IsType<SearchState.Loaded>(model.State).Content;

    [Fact]
    public void TopResultSubscriptionNeedsStateAndChannel()
    {
        bool? Subscribed(MusicItem top)
        {
            SearchViewModel model = Make(Loader((_, _) => Results([], top)));
            Load(model);
            return Content(model).IsTopResultSubscribed;
        }

        Assert.False(Subscribed(Channel(isSubscribed: false, channelId: "UCchan")));
        Assert.Null(Subscribed(Channel(isSubscribed: true)));
        Assert.Null(Subscribed(Channel(channelId: "UCchan")));
        Assert.Null(Subscribed(Album("MPREb")));
    }

    [Fact]
    public void SubscribingFromTopResultUsesTheChannelIdAndRevertsOnFailure()
    {
        TaskCompletionSource answer = new();
        SearchViewModel model = Make(
            Loader((_, _) => Results([], Channel(false, "UCchan")), subscribe: () => answer.Task), isSignedIn: true);
        Load(model);
        model.ToggleTopResultSubscribed();
        Assert.True(Content(model).IsTopResultSubscribed);
        answer.SetException(Failure());
        _context.Drain();
        Assert.NotNull(_toasts.Message);
        Assert.Equal([("UCchan", true)], _subscriptions);
        Assert.False(Content(model).IsTopResultSubscribed);
    }

    [Theory]
    [InlineData(RemoteFailure.SessionEnded)]
    [InlineData(RemoteFailure.Unauthorized)]
    public void ARejectedSubscriptionReverts(RemoteFailure failure)
    {
        TaskCompletionSource answer = new();
        SearchViewModel model = Make(
            Loader((_, _) => Results([], Channel(false, "UCchan")), subscribe: () => answer.Task), isSignedIn: true);
        Load(model);
        model.ToggleTopResultSubscribed();
        Assert.True(Content(model).IsTopResultSubscribed);
        answer.SetException(new RemoteFailureException(failure));
        _context.Drain();
        Assert.False(Content(model).IsTopResultSubscribed);
        Assert.Equal(failure == RemoteFailure.SessionEnded ? null : Strings.GetString(StringKeys.CouldntUpdateTheSubscription), _toasts.Message);
    }

    [Fact]
    public void GuestToggleSendsNothing()
    {
        SearchViewModel model = Make(Loader((_, _) => Results([], Channel(false, "UCchan"))));
        Load(model);
        model.ToggleTopResultSubscribed();
        _context.Drain();
        Assert.Empty(_subscriptions);
        Assert.False(Content(model).IsTopResultSubscribed);
    }

    [Fact]
    public void UnfilteredResultsAreGroupedInFixedOrderAndCapped()
    {
        MusicItem[] items =
        [
            Link("l1"), Playlist("p1"), Artist("r1"), Album("a1"), Video("v1"),
            .. Enumerable.Range(1, 6).Select(i => Song($"s{i}")),
        ];
        SearchViewModel model = Make(Loader((_, _) => Results(items, chips: AllChips)));
        Load(model);
        SearchContent page = Content(model);
        Assert.False(page.IsFiltered);
        Assert.Equal(
            [SearchSectionKind.Songs, SearchSectionKind.Videos, SearchSectionKind.Albums, SearchSectionKind.Artists, SearchSectionKind.Playlists],
            page.Sections.Select(section => section.Kind));
        Assert.Equal(SearchSections.RowLimit, page.Sections[0].Items.Count);
        Assert.DoesNotContain(Link("l1"), page.Sections.SelectMany(section => section.Items));
    }

    [Fact]
    public void ShowAllParamsResolveByPrefix()
    {
        EquatableList<SearchSection> sections =
            SearchSections.Of([Song("s"), Video("v"), Album("a"), Artist("r"), Playlist("p")], [.. AllChips]);
        Assert.Equal(
            [AllChips[0].SearchParams, AllChips[1].SearchParams, AllChips[2].SearchParams, AllChips[4].SearchParams, AllChips[3].SearchParams],
            sections.Select(section => section.ShowAllParams));
    }

    [Fact]
    public void PodcastsAndEpisodesGetTheirOwnSectionsAfterPlaylists()
    {
        MusicItem[] items =
        [
            new MusicItem.EpisodeItem(new Episode(VideoId.Create("e1"), "E")),
            new MusicItem.PodcastItem(new Podcast("MPSP1", "P")),
            Playlist("p"),
            Song("s"),
        ];
        Assert.Equal(
            [SearchSectionKind.Songs, SearchSectionKind.Playlists, SearchSectionKind.Podcasts, SearchSectionKind.Episodes],
            SearchSections.Of(items, []).Select(section => section.Kind));
    }

    [Fact]
    public void PlaylistsFallBackToFeaturedAndMissingChipsGiveNil()
    {
        Chip[] featuredOnly = [.. AllChips.Where(chip => chip.Title != "Community playlists")];
        Assert.Equal(AllChips[5].SearchParams, SearchSections.Of([Playlist("p")], featuredOnly)[0].ShowAllParams);
        Assert.Null(SearchSections.Of([Song("s")], [])[0].ShowAllParams);
    }

    [Fact]
    public void SelectedChipMakesTheResultFilteredAndPaged()
    {
        SearchViewModel model = Make(Loader((_, _) => Results([Song("a")], chips: SongsSelected, next: "t1")), "EgWKAQII");
        Load(model);
        Assert.True(Content(model).IsFiltered);
        Assert.Equal(BrowsePaging.Idle, Content(model).Paging);
        Assert.Empty(Content(model).Sections);
    }

    [Fact]
    public void LoadMoreAppendsOnceAndStopsOnARepeatedToken()
    {
        SearchViewModel model = Make(
            Loader((_, _) => Results([Song("a")], chips: SongsSelected, next: "t1"), _ => More([Song("b")], "t1")), "EgWKAQII");
        Load(model);
        model.LoadMore();
        model.LoadMore();
        _context.Drain();
        Assert.Equal(BrowsePaging.Done, Content(model).Paging);
        Assert.Equal([Song("a"), Song("b")], Content(model).Items);
        Assert.Equal(["t1"], _tokens);
        model.LoadMore();
        Assert.Equal(["t1"], _tokens);
    }

    [Fact]
    public void ReconnectReloadsAFailedSearchAndResetsFailedPaging()
    {
        SearchViewModel model = Make(
            Loader(
                (_, _) => _searches.Count == 1 ? throw Failure() : Results([Song("a")], chips: SongsSelected, next: "t1"),
                _ => throw Failure()),
            "EgWKAQII");
        Load(model);
        SearchLoadKey before = model.LoadKey;
        model.ReloadIfFailed();
        Assert.NotEqual(before, model.LoadKey);
        Load(model);
        model.LoadMore();
        _context.Drain();
        Assert.Equal(BrowsePaging.Failed, Content(model).Paging);
        model.ReloadIfFailed();
        Assert.Equal(BrowsePaging.Idle, Content(model).Paging);
        Assert.Single(_tokens);
    }

    [Fact]
    public void LoadMoreFailureCanBeRetried()
    {
        SearchViewModel model = Make(
            Loader(
                (_, _) => Results([Song("a")], chips: SongsSelected, next: "t1"),
                _ => _tokens.Count == 1 ? throw Failure() : More([Song("b")])),
            "EgWKAQII");
        Load(model);
        model.LoadMore();
        _context.Drain();
        Assert.Equal(BrowsePaging.Failed, Content(model).Paging);
        model.RetryMore();
        _context.Drain();
        Assert.Equal(BrowsePaging.Done, Content(model).Paging);
        Assert.Equal(2, Content(model).Items.Count);
    }

    [Fact]
    public void EmptyResultsGiveEmptyAndATopResultAloneDoesNot()
    {
        SearchViewModel empty = Make(Loader((_, _) => Results([])));
        Load(empty);
        Assert.IsType<SearchState.Empty>(empty.State);
        SearchViewModel topOnly = Make(Loader((_, _) => Results([], Artist("r"))));
        Load(topOnly);
        Assert.Equal(Artist("r"), Content(topOnly).TopResult);
    }

    [Fact]
    public void ErrorGivesFailedAndRetryRefetches()
    {
        SearchViewModel model = Make(Loader((_, _) => _searches.Count == 1 ? throw Failure() : Results([Song("a")])));
        Load(model);
        Assert.IsType<SearchState.Failed>(model.State);
        SearchLoadKey before = model.LoadKey;
        model.Retry();
        Assert.NotEqual(before, model.LoadKey);
        Load(model);
        Assert.IsType<SearchState.Loaded>(model.State);
        Assert.Equal(2, _searches.Count);
    }

    [Fact]
    public void NotReadyDoesNotFetchUntilReady()
    {
        SearchViewModel model = Make(Loader((_, _) => Results([Song("a")])));
        model.IsReady = false;
        Load(model);
        Assert.Empty(_searches);
        model.IsReady = true;
        Load(model);
        Assert.IsType<SearchState.Loaded>(model.State);
    }

    [Fact]
    public void StaleResponseAfterCancelInFlightIsDropped()
    {
        TaskCompletionSource<SearchResults> answer = new();
        SearchViewModel model = Make(Loader((_, _) => answer.Task));
        Task load = model.LoadAsync(cancellationToken: TestContext.Current.CancellationToken);
        model.CancelInFlight();
        answer.SetResult(OneSong());
        _context.Drain();
        Assert.True(load.IsCompletedSuccessfully);
        Assert.IsType<SearchState.Loading>(model.State);
    }

    [Fact]
    public void SeededChipsSurviveLoadingAndSelectionFollowsTheRoute()
    {
        TaskCompletionSource<SearchResults> answer = new();
        SearchViewModel model = Make(Loader((_, _) => answer.Task), "EgWKAQII", AllChips);
        _ = model.LoadAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(AllChips, model.Chips);
        Assert.True(model.IsChipSelected(new Chip("Songs", SearchParams: "EgWKAQII")));
        Assert.False(model.IsAllSelected);
        answer.SetResult(OneSong());
        _context.Drain();
        Assert.True(model.IsAllSelected);
    }

    [Fact]
    public void StoreSeedsANewModelWithTheChipsOfTheSameQuery()
    {
        BrowseStore store = MakeStore();
        SearchViewModel first = store.SearchModelFor(new Route.Search("q", null))!;
        Load(first);
        SearchViewModel? second = store.SearchModelFor(new Route.Search("q", AllChips[0].SearchParams));
        Assert.Equal(AllChips, second!.Chips);
        Assert.Empty(store.SearchModelFor(new Route.Search("other", null))!.Chips);
        Assert.Null(store.SearchModelFor(new Route.Album("x")));
    }

    [Theory]
    [InlineData("EgWKAQIIAWoK", SearchSectionKind.Songs)]
    [InlineData("EgWKAQIQAWoK", SearchSectionKind.Videos)]
    [InlineData("EgWKAQIYAWoK", SearchSectionKind.Albums)]
    [InlineData("EgWKAQIgAWoK", SearchSectionKind.Artists)]
    [InlineData("EgeKAQQoAEABX", SearchSectionKind.Playlists)]
    [InlineData("EgeKAQQoADgBX", SearchSectionKind.Playlists)]
    [InlineData("EgWKAQJQAWoK", SearchSectionKind.Podcasts)]
    [InlineData("EgWKAQJIAWoK", SearchSectionKind.Episodes)]
    public void FilterParamsMapToTheirKind(string filter, SearchSectionKind kind) => Assert.Equal(kind, SearchSections.KindOf(filter));

    [Fact]
    public void MissingOrUnknownFilterParamsHaveNoKind()
    {
        Assert.Null(SearchSections.KindOf(null));
        Assert.Null(SearchSections.KindOf("zzz"));
    }

    // ---- Logic that sits in the macOS view and store ----

    [Fact]
    public void TheChipRowStartsWithAllAndSelectsOneChip()
    {
        SearchViewModel model = Make(Loader((_, _) => Results([Song("a")], chips: SongsSelected)), "EgWKAQII");
        Assert.Empty(model.ChipItems());
        Load(model);
        Assert.Equal([new Chip(Strings.GetString(StringKeys.All)), SongsSelected[0]], model.ChipItems());
        SearchViewModel unfiltered = Make(Loader((_, _) => Results([Song("a")])), chips: AllChips);
        Assert.Equal([true, .. AllChips.Select(_ => false)], unfiltered.ChipItems().Select(chip => chip.IsSelected));
    }

    [Fact]
    public void AFilterSwapsThePageAndTheWayBackPopsIt()
    {
        NavigationModel navigation = new();
        Route all = new Route.Search("q", null);
        Route songs = new Route.Search("q", "s");
        Chip allChip = new("All");
        navigation.Push(all);
        SearchViewModel model = Make(Loader((_, _) => Results([])));
        model.SelectChip(new Chip("Songs", SearchParams: "s"), navigation);
        Assert.Equal([songs], navigation.PathFor(navigation.Selection));
        model.SelectChip(new Chip("Songs", SearchParams: "s", IsSelected: true), navigation);
        Assert.Equal([all], navigation.PathFor(navigation.Selection));

        // "Show all" stacks the filtered page over All; going to All is then a step back.
        navigation.Push(songs);
        model.SelectChip(allChip, navigation);
        Assert.Equal([all], navigation.PathFor(navigation.Selection));
    }

    [Fact]
    public void TheStoreKeepsSearchModelsUntilResetAndHoldsThemWithTheGate()
    {
        BrowseStore store = MakeStore();
        Route route = new Route.Search("q", null);
        SearchViewModel model = store.SearchModelFor(route)!;
        Assert.Same(model, store.SearchModelFor(route));
        store.SetReady(false);
        Assert.False(model.IsReady);
        store.Reset();
        SearchViewModel fresh = store.SearchModelFor(route)!;
        Assert.NotSame(model, fresh);
        Assert.False(fresh.IsReady);
    }

    private BrowseStore MakeStore() => new(
        new BrowseLoader((_, _) => throw Failure(), (_, _) => throw Failure()),
        Loader((_, _) => Results([Song("a")], chips: AllChips)),
        EntityPages.Stub,
        LibraryTestLoader.Stub,
        _toasts,
        Strings,
        () => false,
        () => null,
        new Preferences(new InMemorySettingsStore()));
}
