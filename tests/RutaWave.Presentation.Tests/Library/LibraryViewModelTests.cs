using RutaWave.AppSettings;
using RutaWave.Music.Catalog;
using RutaWave.Music.Library;
using RutaWave.Music.Tests.Library;
using RutaWave.Presentation.Browse;
using RutaWave.Presentation.Library;
using RutaWave.Presentation.Navigation;
using RutaWave.Presentation.Tests.Entity;
using Xunit;

namespace RutaWave.Presentation.Tests.Library;

/// <summary>Port of the macOS <c>LibraryModelTests</c>; answers wait on task sources where those tests sleep.</summary>
public sealed class LibraryViewModelTests : IDisposable
{
    private const string Landing = "FEmusic_library_landing";
    private const string LikedPlaylists = "FEmusic_liked_playlists";
    private const string LikedAlbums = "FEmusic_liked_albums";

    private static readonly Chip[] SectionChips =
    [
        new("Playlists", BrowseTarget.LikedPlaylists, IsSelected: true),
        new("Songs", BrowseTarget.LikedSongs),
        new("Albums", BrowseTarget.LikedAlbums),
        new("Artists", BrowseTarget.LibraryArtists),
    ];

    private static readonly string[] Orders = ["Recent activity", "A to Z", "Z to A"];

    private readonly SingleThreadedContext _context = SingleThreadedContext.Install();
    private readonly Preferences _preferences = new(new InMemorySettingsStore());
    private readonly List<string> _calls = [];

    public void Dispose() => _context.Dispose();

    private static MusicItem.PlaylistItem Playlist(string id) => new(new Playlist("VL" + id, id));

    private static MusicItem.AlbumItem Album(string id) => new(new Album(id, id));

    private static LibraryPage Page(MusicItem[] items, string? next = null, Chip[]? sections = null, LibrarySort[]? sorts = null) =>
        new([.. sections ?? SectionChips], [.. sorts ?? []], new Page<MusicItem>([.. items], next));

    private static Page<MusicItem> More(MusicItem[] items, string? next = null) => new([.. items], next);

    private static LibrarySort[] ServerSorts(int selected = 0) =>
        [.. Orders.Select((title, i) => new LibrarySort(title, $"p{i}", i == selected))];

    private static LibraryLoader Pages(Func<BrowseTarget, LibraryPage> page, Func<string, Page<MusicItem>>? more = null) =>
        LibraryTestLoader.Stub with
        {
            Page = (target, _) => Answer(() => page(target)),
            More = (token, _) => Answer(() => (more ?? (_ => More([])))(token)),
        };

    private static Task<T> Answer<T>(Func<T> make)
    {
        try
        {
            return Task.FromResult(make());
        }
        catch (HttpRequestException failure)
        {
            return Task.FromException<T>(failure);
        }
    }

    private LibraryViewModel Model(LibraryLoader loader) => new(loader, _preferences, EntityPages.Strings);

    private void Load(LibraryViewModel model)
    {
        _ = model.LoadAsync(cancellationToken: TestContext.Current.CancellationToken);
        _context.Drain();
    }

    private LibraryViewModel Loaded(LibraryLoader loader)
    {
        LibraryViewModel model = Model(loader);
        Load(model);
        return model;
    }

    private void LoadMore(LibraryViewModel model)
    {
        model.LoadMore();
        _context.Drain();
    }

    private static LibraryContent? Content(LibraryViewModel model) => (model.State as LibraryState.Loaded)?.Content;

    private static BrowsePaging? Paging(LibraryViewModel model) => Content(model)?.Paging;

    private static string[] Titles(LibraryViewModel model) => [.. (Content(model)?.Items ?? []).Select(item => item switch
    {
        MusicItem.PlaylistItem { Value.Title: var title } => title,
        MusicItem.AlbumItem { Value.Title: var title } => title,
        _ => "?",
    })];

    private static bool[] Selected(LibraryViewModel model) => [.. model.Sections.Select(chip => chip.IsSelected)];

    private static bool[] SelectedSorts(LibraryViewModel model) => [.. model.SortOptions.Select(option => option.IsSelected)];

    [Fact]
    public void ARevisitedSectionShowsItsCacheAndThenRefreshes()
    {
        bool isOpen = false;
        TaskCompletionSource<Page<MusicItem>> never = new();
        LibraryLoader loader = Pages(target =>
            target == BrowseTarget.LikedAlbums ? Page([Album("x")])
            : isOpen ? Page([Playlist("new")]) : Page([Playlist("a")], "t")) with { More = (_, _) => never.Task };
        LibraryViewModel model = Loaded(loader);
        LoadMore(model);
        model.SelectSection(SectionChips[2]);
        Load(model);
        isOpen = true;
        model.SelectSection(SectionChips[0]);
        Assert.Equal(["a"], Titles(model));
        Assert.Equal(BrowsePaging.Idle, Paging(model));
        Load(model);
        Assert.Equal(["new"], Titles(model));
    }

    [Fact]
    public void ARemovedPlaylistDoesNotComeBackFromTheCache()
    {
        LibraryViewModel model = Loaded(Pages(target =>
            target == BrowseTarget.LikedAlbums ? Page([Album("x")]) : Page([Playlist("a"), Playlist("b")])));
        model.SelectSection(SectionChips[2]);
        model.Remove("VLa");
        model.SelectSection(SectionChips[0]);
        Assert.Equal(["b"], Titles(model));
    }

    [Fact]
    public void PlaylistCoversOutliveASectionSwitch()
    {
        Uri cover = new("https://example.invalid/a.jpg");
        LibraryViewModel model = Model(Pages(target => target == BrowseTarget.LikedAlbums
            ? Page([Album("x")])
            : Page([new MusicItem.PlaylistItem(new Playlist("VLa", "a", ThumbnailUrl: cover)), Playlist("b")], sorts: ServerSorts())));
        int announced = 0;
        model.PropertyChanged += (_, e) => announced += e.PropertyName == nameof(LibraryViewModel.PlaylistCovers) ? 1 : 0;
        Assert.Empty(model.PlaylistCovers);
        Load(model);
        Assert.Equal(new Dictionary<string, Uri> { ["VLa"] = cover }, model.PlaylistCovers);
        model.SelectSort(model.SortOptions[1]);
        Assert.Equal(new Dictionary<string, Uri> { ["VLa"] = cover }, model.PlaylistCovers);
        model.SelectSection(SectionChips[2]);
        Load(model);
        Assert.Equal(new Dictionary<string, Uri> { ["VLa"] = cover }, model.PlaylistCovers);
        Assert.Equal(1, announced);
    }

    [Fact]
    public void AFailedRefreshOfARevisitedSectionKeepsItsCacheUntilReconnect()
    {
        int calls = 0;
        LibraryViewModel model = Loaded(Pages(target =>
        {
            if (target == BrowseTarget.LibraryLanding)
            {
                return Page([]);
            }

            if (target == BrowseTarget.LikedAlbums)
            {
                return Page([Album("x")]);
            }

            return ++calls == 2 ? throw new HttpRequestException() : Page([Playlist($"v{calls}")]);
        }));
        model.SelectSection(SectionChips[2]);
        Load(model);
        model.SelectSection(SectionChips[0]);
        Load(model);
        Assert.Equal(["v1"], Titles(model));
        model.ReloadIfFailed();
        Load(model);
        Assert.Equal(["v3"], Titles(model));
    }

    [Fact]
    public void APlaylistCreatedOnAnotherTabAppearsOnReturn()
    {
        bool isCreated = false;
        LibraryViewModel model = Loaded(Pages(target => target == BrowseTarget.LikedAlbums
            ? Page([Album("x")])
            : Page(isCreated ? [Playlist("new"), Playlist("a")] : [Playlist("a")])));
        model.SelectSection(SectionChips[2]);
        Load(model);
        isCreated = true;
        model.Invalidate();
        model.SelectSection(SectionChips[0]);
        Load(model);
        Assert.Equal(["new", "a"], Titles(model));
    }

    [Fact]
    public void KnownSectionsAreNamedByTheAppAndOthersByTheServer()
    {
        LibraryViewModel model = Model(LibraryTestLoader.Stub);
        Assert.Equal("Playlists", model.TitleOf(new Chip("Server wording", BrowseTarget.LikedPlaylists)));
        Assert.Equal("Profiles", model.TitleOf(new Chip("Profiles", new BrowseTarget("FEother"))));
    }

    [Fact]
    public void SubscriptionsAreListedFromTheFirstLoad() =>
        Assert.Equal(BrowseTarget.LibrarySubscriptions, Loaded(Pages(_ => Page([Playlist("a")]))).Sections[^1].Target);

    [Fact]
    public void PlaylistsAreTheDefaultAndLikedMusicIsSynthesized()
    {
        LibraryViewModel model = Loaded(Pages(_ => Page([Playlist("a")])));
        Assert.Equal(LibrarySectionKind.Playlists, Content(model)?.Kind);
        Assert.Equal(Route.LikedMusicBrowseId, Content(model)?.LikedMusic?.BrowseId);
        Assert.Equal(["a"], Titles(model));
        Assert.Equal([true, false, false, false, false], Selected(model));
    }

    [Fact]
    public void PodcastsChipIsNotOffered()
    {
        Chip[] chips = [.. SectionChips, new Chip("Podcasts", BrowseRouting.LibraryPodcasts)];
        LibraryViewModel model = Loaded(Pages(_ => Page([Playlist("a")], sections: chips)));
        Assert.DoesNotContain(model.Sections, chip => chip.Target == BrowseRouting.LibraryPodcasts);
        Assert.Equal(SectionChips.Length + 1, model.Sections.Count);
    }

    [Fact]
    public void StalePodcastsPreferenceFallsBackToPlaylists()
    {
        Chip[] chips = [.. SectionChips, new Chip("Podcasts", BrowseRouting.LibraryPodcasts)];
        _preferences.LibrarySection = BrowseRouting.LibraryPodcasts.BrowseId;
        LibraryViewModel model = Loaded(Pages(_ => Page([Playlist("a")], sections: chips)));
        Assert.Equal(LibraryViewModel.DefaultSection, model.Section);
        Assert.Equal(LibrarySectionKind.Playlists, Content(model)?.Kind);
    }

    [Fact]
    public void EpisodesForLaterCardIsDropped()
    {
        MusicItem episodes = Playlist("SE");
        LibraryViewModel model = Loaded(Pages(
            _ => Page([episodes, Playlist("a")], "t1"), _ => More([episodes, Playlist("b")])));
        Assert.Equal(["a"], Titles(model));
        LoadMore(model);
        Assert.Equal(BrowsePaging.Done, Paging(model));
        Assert.Equal(["a", "b"], Titles(model));
    }

    [Fact]
    public void ReconnectResetsFailedPagingAndReloadsAFailedRefresh()
    {
        LibraryViewModel model = Loaded(Pages(_ => Page([Playlist("a")], "t1"), _ => throw new HttpRequestException()));
        LoadMore(model);
        Assert.Equal(BrowsePaging.Failed, Paging(model));
        model.ReloadIfFailed();
        Assert.Equal(BrowsePaging.Idle, Paging(model));
        LibraryViewModel failing = Loaded(Pages(_ => throw new HttpRequestException()));
        LibraryLoadKey before = failing.LoadKey;
        failing.ReloadIfFailed();
        Assert.NotEqual(before, failing.LoadKey);
    }

    [Fact]
    public void LikedMusicFromTheResponseIsNotDuplicatedInTheItems()
    {
        Uri cover = new("https://x/liked.jpg");
        MusicItem liked = new MusicItem.PlaylistItem(new Playlist("VLLM", "Server liked", ThumbnailUrl: cover));
        LibraryViewModel model = Loaded(Pages(
            _ => Page([Playlist("a"), liked, Playlist("b")], "t1"), _ => More([liked, Playlist("c")])));
        LoadMore(model);
        Assert.Equal(BrowsePaging.Done, Paging(model));
        Assert.Equal(["a", "b", "c"], Titles(model));
        Assert.Equal("Liked music", Content(model)?.LikedMusic?.Title);
        Assert.Equal(cover, Content(model)?.LikedMusic?.ThumbnailUrl);
    }

    [Fact]
    public void RememberedSectionLoadsFirstAndIsMarkedSelected()
    {
        _preferences.LibrarySection = LikedAlbums;
        LibraryViewModel model = Loaded(Pages(target =>
        {
            _calls.Add(target.BrowseId);
            return Page([Album("x")]);
        }));
        Assert.Equal([LikedAlbums, Landing], _calls);
        Assert.Equal(LibrarySectionKind.Albums, Content(model)?.Kind);
        Assert.Equal([false, false, true, false, false], Selected(model));
    }

    [Fact]
    public void RememberedSectionThatIsNotOfferedFallsBackToPlaylists()
    {
        _preferences.LibrarySection = "FEmusic_library_retired";
        LibraryViewModel model = Loaded(Pages(target =>
        {
            _calls.Add(target.BrowseId);
            return Page([Playlist("a")]);
        }));
        Assert.Equal(["FEmusic_library_retired", Landing, LikedPlaylists], _calls);
        Assert.Equal(LibrarySectionKind.Playlists, Content(model)?.Kind);
    }

    [Fact]
    public void SelectingASectionReloadsAndRemembersIt()
    {
        LibraryViewModel model = Loaded(Pages(target =>
        {
            _calls.Add(target.BrowseId);
            return Page([Album(target.BrowseId)]);
        }));
        LibraryLoadKey before = model.LoadKey;
        bool isAnnounced = false;
        model.PropertyChanged += (_, e) => isAnnounced |= e.PropertyName == nameof(LibraryViewModel.LoadKey);
        model.SelectSection(SectionChips[2]);
        Assert.IsType<LibraryState.Loading>(model.State);
        Assert.NotEqual(before, model.LoadKey);
        Assert.True(isAnnounced);
        Load(model);
        Assert.Equal([LikedPlaylists, Landing, LikedAlbums], _calls);
        Assert.Equal(LikedAlbums, _preferences.LibrarySection);
        Assert.Equal([LikedAlbums], Titles(model));
    }

    [Fact]
    public void SwitchingBackToAnEarlierSectionStillReloads()
    {
        LibraryViewModel model = Loaded(Pages(target => Page([Album(target.BrowseId)])));
        model.SelectSection(SectionChips[1]);
        model.SelectSection(SectionChips[0]);
        Load(model);
        Assert.Equal([LikedPlaylists], Titles(model));
    }

    [Fact]
    public void ServerSortReloadsWithTheOptionsTokenAndIsRememberedByLabel()
    {
        LibraryViewModel model = Loaded(Sorting());
        Assert.Equal(["Recent activity", "A to Z", "Z to A"], model.SortOptions.Select(option => option.Title));
        model.SelectSort(model.SortOptions[1]);
        Load(model);
        Assert.Equal([LikedPlaylists, Landing, "p1"], _calls);
        Assert.Equal([false, true, false], SelectedSorts(model));
        Assert.Equal(["b"], Titles(model));
        Assert.Equal("A to Z", _preferences.GetLibrarySort(LikedPlaylists));
    }

    private LibraryLoader Sorting() => Pages(target =>
    {
        _calls.Add(target.BrowseId);
        return Page([Playlist("a")], sorts: ServerSorts());
    }) with
    {
        Reload = (token, _) =>
        {
            _calls.Add(token);
            return Task.FromResult(Page([Playlist("b")], sorts: ServerSorts(token[1] - '0')));
        },
    };

    [Fact]
    public void AReloadWithoutAHeaderKeepsTheOrdersAndMarksTheChosenOne()
    {
        LibraryViewModel model = Loaded(Pages(_ => Page([Playlist("a")], sorts: ServerSorts())) with
        {
            Reload = (_, _) => Task.FromResult(Page([Playlist("b")], sections: [])),
        });
        model.SelectSort(model.SortOptions[2]);
        Load(model);
        Assert.Equal(["Recent activity", "A to Z", "Z to A"], model.SortOptions.Select(option => option.Title));
        Assert.Equal([false, false, true], SelectedSorts(model));
        Assert.Equal(SectionChips.Length + 1, model.Sections.Count);
    }

    [Fact]
    public void RememberedServerSortIsRequestedOnFirstLoad()
    {
        _preferences.SetLibrarySort("Z to A", LikedPlaylists);
        LibraryViewModel model = Loaded(Sorting());
        Assert.Equal([LikedPlaylists, Landing, "p2"], _calls);
        Assert.Equal([false, false, true], SelectedSorts(model));
    }

    [Fact]
    public void RememberedSortThatIsNotOfferedFallsBackToTheResponsesSelection()
    {
        _preferences.SetLibrarySort("Gone", LikedPlaylists);
        LibraryViewModel model = Loaded(Sorting());
        Assert.Equal([LikedPlaylists, Landing], _calls);
        Assert.Equal([true, false, false], SelectedSorts(model));
    }

    [Fact]
    public void SectionChipsComeFromTheLandingPageWithSubFiltersAfterTheirSibling()
    {
        _preferences.LibrarySection = BrowseTarget.LibraryArtists.BrowseId;
        LibraryViewModel model = Loaded(Pages(target => target == BrowseTarget.LibraryLanding
            ? Page([])
            : Page([], sections:
            [
                new Chip("Artists", BrowseTarget.LibraryArtists, IsSelected: true),
                new Chip("Subscriptions", BrowseTarget.LibrarySubscriptions),
            ])));
        Assert.Equal(["Playlists", "Songs", "Albums", "Artists", "Subscriptions"], model.Sections.Select(chip => chip.Title));
        Assert.Equal([false, false, false, true, false], Selected(model));
    }

    [Fact]
    public void LocalSortOrdersLoadedItemsAndTogglesOff()
    {
        LibraryViewModel model = Loaded(Pages(_ => Page([Album("b"), Album("c"), Album("a")])));
        Assert.Equal(["A to Z", "Z to A"], model.SortOptions.Select(option => option.Title));
        model.SelectSort(model.SortOptions[0]);
        Assert.Equal(["a", "b", "c"], Titles(model));
        Assert.Equal(LibraryViewModel.LocalAscending, _preferences.GetLibrarySort(LikedPlaylists));
        model.SelectSort(model.SortOptions[1]);
        Assert.Equal(["c", "b", "a"], Titles(model));
        model.SelectSort(model.SortOptions[1]);
        Assert.Equal(["b", "c", "a"], Titles(model));
        Assert.Null(_preferences.GetLibrarySort(LikedPlaylists));
    }

    /// <summary>The macOS app compares as Finder does.</summary>
    [Fact]
    public void LocalSortReadsNumbersAndIgnoresCase()
    {
        LibraryViewModel model = Loaded(Pages(_ => Page([Album("Mix 10"), Album("zoo"), Album("mix 2"), Album("Apple")])));
        model.SelectSort(model.SortOptions[0]);
        Assert.Equal(["Apple", "mix 2", "Mix 10", "zoo"], Titles(model));
    }

    [Fact]
    public void LocalSortIsRememberedAndAppliesToLaterPages()
    {
        _preferences.SetLibrarySort(LibraryViewModel.LocalDescending, LikedPlaylists);
        LibraryViewModel model = Loaded(Pages(_ => Page([Album("b"), Album("a")], "t1"), _ => More([Album("c")])));
        Assert.Equal(["b", "a"], Titles(model));
        LoadMore(model);
        Assert.Equal(BrowsePaging.Done, Paging(model));
        Assert.Equal(["c", "b", "a"], Titles(model));
    }

    [Fact]
    public void PagingAppendsWithoutDuplicatesAndStopsOnARepeatedToken()
    {
        LibraryViewModel model = Loaded(Pages(_ => Page([Album("a"), Album("b")], "t1"), token =>
        {
            _calls.Add(token);
            return _calls.Count == 1 ? More([Album("b"), Album("c")], "t2") : More([Album("d")], "t2");
        }));
        LoadMore(model);
        Assert.Equal(BrowsePaging.Idle, Paging(model));
        Assert.Equal(["a", "b", "c"], Titles(model));
        LoadMore(model);
        Assert.Equal(BrowsePaging.Done, Paging(model));
        Assert.Equal(["a", "b", "c", "d"], Titles(model));
        LoadMore(model);
        Assert.Equal(["t1", "t2"], _calls);
    }

    [Fact]
    public void ARepeatedFirstPageEndsPaging()
    {
        LibraryViewModel model = Loaded(Pages(_ => Page([Album("a")], "t1"), _ => More([Album("a")], "t2")));
        LoadMore(model);
        Assert.Equal(BrowsePaging.Done, Paging(model));
        Assert.Equal(["a"], Titles(model));
    }

    [Fact]
    public void APagingFailureCanBeRetried()
    {
        int calls = 0;
        LibraryViewModel model = Loaded(Pages(
            _ => Page([Album("a")], "t1"), _ => ++calls == 1 ? throw new HttpRequestException() : More([Album("b")])));
        LoadMore(model);
        Assert.Equal(BrowsePaging.Failed, Paging(model));
        model.RetryMore();
        _context.Drain();
        Assert.Equal(BrowsePaging.Done, Paging(model));
        Assert.Equal(["a", "b"], Titles(model));
    }

    [Fact]
    public void AnEmptySectionIsLoadedWithNoItems()
    {
        _preferences.LibrarySection = "FEmusic_liked_videos";
        LibraryViewModel model = Loaded(Pages(_ => Page([])));
        Assert.Equal(LibrarySectionKind.Songs, Content(model)?.Kind);
        Assert.Equal(0, Content(model)?.Items.Count);
    }

    [Fact]
    public void AFailedLoadCanBeRetried()
    {
        int calls = 0;
        LibraryViewModel model = Loaded(Pages(_ => ++calls == 1 ? throw new HttpRequestException() : Page([Album("a")])));
        Assert.IsType<LibraryState.Failed>(model.State);
        model.Retry();
        Load(model);
        Assert.Equal(["a"], Titles(model));
    }

    [Fact]
    public void ContainsFindsAnAlbumOnlyInTheAlbumsSection()
    {
        LibraryViewModel model = Loaded(Pages(target =>
            target == BrowseTarget.LikedAlbums ? Page([Album("x")]) : Page([Album("p")])));
        Assert.False(model.ContainsAlbum("p"));
        model.SelectSection(SectionChips[2]);
        Load(model);
        Assert.True(model.ContainsAlbum("x"));
        Assert.False(model.ContainsAlbum("p"));
    }

    [Fact]
    public void RemoveDropsAPlaylistFromTheItems()
    {
        LibraryViewModel model = Loaded(Pages(_ => Page([Playlist("a"), Playlist("b")])));
        model.Remove("VLa");
        Assert.Equal(["b"], Titles(model));
    }

    [Fact]
    public void InvalidateReloadsWhileTheContentStaysVisible()
    {
        TaskCompletionSource<LibraryPage> second = new();
        int calls = 0;
        LibraryViewModel model = Loaded(LibraryTestLoader.Stub with
        {
            Page = (target, _) => target == BrowseTarget.LibraryLanding ? Task.FromResult(Page([]))
                : ++calls == 1 ? Task.FromResult(Page([Album("a1")])) : second.Task,
        });
        model.Invalidate();
        Load(model);
        Assert.Equal(["a1"], Titles(model));
        second.SetResult(Page([Album("a2")]));
        _context.Drain();
        Assert.Equal(["a2"], Titles(model));
    }

    [Fact]
    public void AFailedRefreshKeepsTheContent()
    {
        int calls = 0;
        LibraryViewModel model = Loaded(Pages(target =>
            target == BrowseTarget.LibraryLanding ? Page([])
            : ++calls > 1 ? throw new HttpRequestException() : Page([Album("a")])));
        model.Invalidate();
        Load(model);
        Assert.Equal(["a"], Titles(model));
    }

    [Fact]
    public void CancelInFlightDropsLateResultsAndStopsLoading()
    {
        TaskCompletionSource<LibraryPage> answer = new();
        LibraryViewModel model = Loaded(LibraryTestLoader.Stub with { Page = (_, _) => answer.Task });
        model.CancelInFlight();
        answer.SetResult(Page([Album("a")]));
        _context.Drain();
        Load(model);
        Assert.IsType<LibraryState.Loading>(model.State);
    }

    [Theory]
    [InlineData("FEmusic_liked_playlists", LibrarySectionKind.Playlists)]
    [InlineData("FEmusic_liked_videos", LibrarySectionKind.Songs)]
    [InlineData("FEmusic_liked_albums", LibrarySectionKind.Albums)]
    [InlineData("FEmusic_library_corpus_track_artists", LibrarySectionKind.Artists)]
    [InlineData("FEmusic_library_corpus_artists", LibrarySectionKind.Artists)]
    [InlineData("FEmusic_library_non_music_audio_list", LibrarySectionKind.Playlists)]
    public void KindIsDerivedFromTheSectionBrowseId(string browseId, LibrarySectionKind kind) =>
        Assert.Equal(kind, LibraryViewModel.KindOf(browseId));

    [Fact]
    public void LoadsAllPagesToTheEndOneRequestAtATime()
    {
        LibraryViewModel model = Loaded(Pages(_ => Page([Album("a")], "t1"), token =>
        {
            _calls.Add(token);
            return token == "t1" ? More([Album("b")], "t2") : More([Album("c")]);
        }));
        model.LoadsAll = true;
        _context.Drain();
        Assert.Equal(BrowsePaging.Done, Paging(model));
        Assert.Equal(["a", "b", "c"], Titles(model));
        Assert.Equal(["t1", "t2"], _calls);
    }

    [Fact]
    public void LoadsAllStopsOnFailureAndResumesOnRetry()
    {
        LibraryViewModel model = Loaded(Pages(_ => Page([Album("a")], "t1"), token =>
        {
            _calls.Add(token);
            return _calls.Count == 1 ? throw new HttpRequestException() : More([Album("b")]);
        }));
        model.LoadsAll = true;
        _context.Drain();
        Assert.Equal(BrowsePaging.Failed, Paging(model));
        Assert.Equal(["t1"], _calls);
        model.RetryMore();
        _context.Drain();
        Assert.Equal(BrowsePaging.Done, Paging(model));
        Assert.Equal(["a", "b"], Titles(model));
    }

    [Fact]
    public void ClearingLoadsAllLetsTheInFlightPageLandAndRequestsNoMore()
    {
        TaskCompletionSource<Page<MusicItem>> answer = new();
        LibraryViewModel model = Loaded(Waiting(answer));
        model.LoadsAll = true;
        model.LoadsAll = false;
        answer.SetResult(More([Album("b")], "t2"));
        _context.Drain();
        Assert.Equal(BrowsePaging.Idle, Paging(model));
        Assert.Equal(["a", "b"], Titles(model));
        Assert.Equal(["t1"], _calls);
    }

    private LibraryLoader Waiting(TaskCompletionSource<Page<MusicItem>> answer) => Pages(_ => Page([Album("a")], "t1")) with
    {
        More = (token, _) =>
        {
            _calls.Add(token);
            return answer.Task;
        },
    };

    [Fact]
    public void CancellingStopsLoadsAll()
    {
        TaskCompletionSource<Page<MusicItem>> answer = new();
        LibraryViewModel model = Loaded(Waiting(answer));
        model.LoadsAll = true;
        model.CancelInFlight();
        answer.SetResult(More([Album("b")], "t2"));
        _context.Drain();
        Assert.Equal(["t1"], _calls);
        Assert.Equal(["a"], Titles(model));
    }

    [Fact]
    public void LoadsAllEndsOnAGuestContinuationThatRepeatsPageOne()
    {
        LibraryViewModel model = Loaded(Pages(_ => Page([Album("a")], "t1"), _ => More([Album("a")], "t2")));
        model.LoadsAll = true;
        _context.Drain();
        Assert.Equal(BrowsePaging.Done, Paging(model));
    }

    [Fact]
    public void SwitchingSectionWhileLoadsAllChainsTheNewSection()
    {
        LibraryViewModel model = Loaded(Pages(
            target => target == BrowseTarget.LikedAlbums ? Page([Album("x")], "t1") : Page([Playlist("a")]), _ => More([Album("y")])));
        model.LoadsAll = true;
        model.SelectSection(SectionChips[2]);
        Load(model);
        Assert.Equal(BrowsePaging.Done, Paging(model));
        Assert.Equal(["x", "y"], Titles(model));
    }

    /// <summary>The push animation of a page runs to its end before the list is built.</summary>
    [Fact]
    public void AnswerWaitsForThePushToEnd()
    {
        TaskCompletionSource pushEnd = new();
        LibraryViewModel model = Model(Pages(_ => Page([Playlist("a")])));
        _ = model.LoadAsync(pushEnd.Task, TestContext.Current.CancellationToken);
        _context.Drain();
        Assert.Null(Content(model));
        pushEnd.SetResult();
        _context.Drain();
        Assert.Equal(["a"], Titles(model));
    }
}
