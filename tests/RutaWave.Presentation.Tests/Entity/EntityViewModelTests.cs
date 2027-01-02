using RutaWave.AppSettings;
using RutaWave.Music.Catalog;
using RutaWave.Music.Library;
using RutaWave.Music.SharedKernel;
using RutaWave.Music.Tests.Library;
using RutaWave.Presentation.Browse;
using RutaWave.Presentation.Entity;
using RutaWave.Presentation.Navigation;
using RutaWave.Presentation.Shell;
using RutaWave.Presentation.Tests.Library;
using RutaWave.Presentation.Tests.Search;
using Xunit;
using static RutaWave.Presentation.Tests.Entity.EntityPages;

namespace RutaWave.Presentation.Tests.Entity;

/// <summary>Port of the macOS <c>EntityModelTests</c>; answers wait on task sources where those tests sleep.</summary>
public sealed partial class EntityViewModelTests : IDisposable
{
    private static readonly EntityKind AlbumKind = new EntityKind.Album(new BrowseTarget("MPREb1"));

    private readonly SingleThreadedContext _context = SingleThreadedContext.Install();
    private readonly ToastCenter _toasts = new();
    private readonly List<string> _calls = [];
    private readonly List<LibraryChange> _changes = [];

    public void Dispose() => _context.Dispose();

    private static EntityLoader Lists(PlaylistPage page) => Stub with { Playlist = (_, _) => Task.FromResult(page) };

    private static MusicItem.TrackItem Item(string id) => new MusicItem.TrackItem(Song(id));

    private static RemoteFailureException Rejected(RemoteFailure failure) => new(failure);

    private void Load(EntityViewModel model)
    {
        _ = model.LoadAsync(cancellationToken: TestContext.Current.CancellationToken);
        _context.Drain();
    }

    private EntityViewModel Loaded(EntityLoader loader, EntityKind? kind = null, bool signedIn = true)
    {
        EntityViewModel model = Model(loader, kind, signedIn, _toasts, onLibraryChange: _changes.Add);
        Load(model);
        return model;
    }

    private void LoadMore(EntityViewModel model)
    {
        model.LoadMore();
        _context.Drain();
    }

    private T Result<T>(Task<T> task)
    {
        _context.Drain();
        Assert.True(task.IsCompleted);
        return task.GetAwaiter().GetResult();
    }

    private RateAllList AllTrackIds(EntityViewModel model) => Result(model.AllTrackIdsAsync(TestContext.Current.CancellationToken));

    private static RateAllList Rated(string[] ids, bool isComplete = true) => new([.. ids.Select(VideoId.Create)], isComplete);

    [Fact]
    public void AlbumArtistAndPlaylistMapTheirPages()
    {
        EntityLoader loader = Stub with
        {
            Album = (_, _) => Task.FromResult(Album(saved: true)),
            Artist = (_, _) => Task.FromResult(Artist(subscribed: true)),
            Playlist = (_, _) => Task.FromResult(Playlist(next: "t1")),
        };
        Assert.True(Content(Loaded(loader, AlbumKind))?.IsSaved);
        Assert.True(Content(Loaded(loader, new EntityKind.Artist("UC1")))?.IsSubscribed);
        EntityViewModel playlist = Loaded(loader);
        Assert.Equal(["a", "b"], TrackIds(playlist));
        Assert.Equal(BrowsePaging.Idle, Paging(playlist));
    }

    [Fact]
    public void AnswerWaitsForThePushToEnd()
    {
        TaskCompletionSource pushEnd = new();
        EntityViewModel model = Model(Lists(Playlist()));
        Task load = model.LoadAsync(pushEnd.Task, TestContext.Current.CancellationToken);
        _context.Drain();
        Assert.Null(Content(model));
        pushEnd.SetResult();
        _context.Drain();
        Assert.True(load.IsCompleted);
        Assert.Equal(["a", "b"], TrackIds(model));
    }

    [Fact]
    public void ReconnectReloadsAFailedPageButNotAnUnavailableOne()
    {
        EntityViewModel gone = Loaded(Stub with { Playlist = (_, _) => throw Rejected(RemoteFailure.NotAvailable) });
        EntityLoadKey goneKey = gone.LoadKey;
        gone.ReloadIfFailed();
        Assert.Equal(goneKey, gone.LoadKey);
        EntityViewModel failed = Loaded(Stub);
        EntityLoadKey failedKey = failed.LoadKey;
        failed.ReloadIfFailed();
        Assert.NotEqual(failedKey, failed.LoadKey);
    }

    [Fact]
    public void ReconnectResetsFailedTrackPagingWithoutRequesting()
    {
        EntityViewModel model = Loaded(Lists(Playlist(next: "t1")) with
        {
            MoreTracks = (_, _) =>
            {
                _calls.Add("more");
                throw Failure();
            },
        });
        LoadMore(model);
        Assert.Equal(BrowsePaging.Failed, Paging(model));
        model.ReloadIfFailed();
        _context.Drain();
        Assert.Equal(BrowsePaging.Idle, Paging(model));
        Assert.Equal(["more"], _calls);
    }

    [Fact]
    public void UnavailableAndFailedPagesAreDistinctAndRetryReloads()
    {
        Assert.IsType<EntityState.NotAvailable>(
            Loaded(Stub with { Playlist = (_, _) => throw Rejected(RemoteFailure.NotAvailable) }).State);
        int calls = 0;
        EntityViewModel model = Loaded(Stub with
        {
            Playlist = (_, _) => ++calls == 1 ? throw Failure() : Task.FromResult(Playlist()),
        });
        Assert.IsType<EntityState.Failed>(model.State);
        model.Retry();
        Load(model);
        Assert.Equal(["a", "b"], TrackIds(model));
    }

    [Fact]
    public void NotReadyMakesNoRequest()
    {
        EntityViewModel model = Model(Stub with
        {
            Playlist = (id, _) =>
            {
                _calls.Add(id);
                return Task.FromResult(Playlist());
            },
        });
        model.IsReady = false;
        Load(model);
        Assert.Empty(_calls);
        model.IsReady = true;
        Load(model);
        Assert.Equal(["VLPL1"], _calls);
    }

    [Fact]
    public void PagingAppendsAndStopsOnARepeatedPage()
    {
        EntityViewModel model = Loaded(Lists(Playlist(next: "t1")) with
        {
            MoreTracks = (token, _) => Songs(["c"], token == "t1" ? "t2" : "t3"),
        });
        LoadMore(model);
        Assert.Equal(BrowsePaging.Idle, Paging(model));
        Assert.Equal(3, TrackIds(model).Length);
        LoadMore(model);
        Assert.Equal(BrowsePaging.Done, Paging(model));
        Assert.Equal(["a", "b", "c"], TrackIds(model));
    }

    [Fact]
    public void ABurstOfLoadMoreSendsOneRequest()
    {
        TaskCompletionSource<Page<Track>> answer = new();
        EntityViewModel model = Loaded(Lists(Playlist(["a"], "t1")) with
        {
            MoreTracks = (token, _) =>
            {
                _calls.Add(token);
                return answer.Task;
            },
        });
        for (int i = 0; i < 10; i++)
        {
            model.LoadMore();
        }

        answer.SetResult(new Page<Track>([Song("b")], null));
        _context.Drain();
        Assert.Equal(BrowsePaging.Done, Paging(model));
        Assert.Equal(["t1"], _calls);
    }

    [Fact]
    public void GuestPageOneRepeatEndsPaging()
    {
        EntityViewModel model = Loaded(Lists(Playlist(next: "t1")) with { MoreTracks = (_, _) => Songs(["a", "b"], "t2") });
        LoadMore(model);
        Assert.Equal(BrowsePaging.Done, Paging(model));
        Assert.Equal(["a", "b"], TrackIds(model));
    }

    [Fact]
    public void AFailedPageKeepsTheRowsAndRetryAsksForTheSameToken()
    {
        EntityViewModel model = Loaded(Lists(Playlist(["a"], "t1")) with
        {
            MoreTracks = (token, _) =>
            {
                _calls.Add(token);
                return _calls.Count == 1 ? throw Failure() : Songs(["b"]);
            },
        });
        LoadMore(model);
        Assert.Equal(BrowsePaging.Failed, Paging(model));
        Assert.Equal(["a"], TrackIds(model));
        model.RetryMore();
        _context.Drain();
        Assert.Equal(BrowsePaging.Done, Paging(model));
        Assert.Equal(["t1", "t1"], _calls);
        Assert.Equal(["a", "b"], TrackIds(model));
    }

    [Fact]
    public void SectionsLoadOnlyAfterTheLastPage()
    {
        EntityViewModel model = Loaded(Lists(Playlist(["a"], "t1", "s1")) with
        {
            MoreTracks = (_, _) => Songs([]),
            Sections = (token, _) =>
            {
                _calls.Add(token);
                return Task.FromResult(new Page<Shelf>([new Shelf("Related", ShelfLayout.Cards, [])], null));
            },
        });
        model.LoadSections();
        _context.Drain();
        Assert.Empty(_calls);
        LoadMore(model);
        Assert.Equal(BrowsePaging.Done, Paging(model));
        model.LoadSections();
        model.LoadSections();
        _context.Drain();
        Assert.Equal(1, Content(model)?.Sections.Count);
        Assert.Equal(["s1"], _calls);
    }

    [Fact]
    public void SavingSendsTheBareIdOrTheAudioPlaylistAndRevertsOnFailure()
    {
        TaskCompletionSource answer = new();
        EntityLoader loader = Stub with
        {
            Playlist = (_, _) => Task.FromResult(Playlist()),
            Album = (_, _) => Task.FromResult(Album()),
            Save = (id, saved) =>
            {
                _calls.Add($"{id} {saved}");
                return id == "PL1" ? answer.Task : Task.CompletedTask;
            },
        };
        EntityViewModel album = Loaded(loader, AlbumKind);
        album.ToggleSaved();
        Assert.True(Content(album)?.IsSaved);
        EntityViewModel playlist = Loaded(loader);
        playlist.ToggleSaved();
        Assert.True(Content(playlist)?.IsSaved);
        answer.SetException(Failure());
        _context.Drain();
        Assert.False(Content(playlist)?.IsSaved);
        Assert.Equal("Couldn't update your library", _toasts.Message);
        Assert.Equal(["OLAK1 True", "PL1 True"], _calls);
        Assert.True(Content(album)?.IsSaved);
    }

    [Fact]
    public void GuestMutationsMakeNoRequestAndLeaveStateUntouched()
    {
        EntityViewModel model = Loaded(
            Lists(Playlist()) with
            {
                Save = (_, _) =>
                {
                    _calls.Add("save");
                    return Task.CompletedTask;
                },
                Edit = (_, _) =>
                {
                    _calls.Add("add");
                    return NoRows();
                },
            },
            signedIn: false);
        model.ToggleSaved();
        model.Add(Song("z"));
        _context.Drain();
        Assert.False(Content(model)?.IsSaved);
        Assert.Empty(_calls);
    }

    [Fact]
    public void TheLastSaveIntentWinsOverAnOlderFailure()
    {
        TaskCompletionSource first = new();
        int calls = 0;
        EntityViewModel model = Loaded(Lists(Playlist()) with { Save = (_, _) => ++calls == 1 ? first.Task : Task.CompletedTask });
        model.ToggleSaved();
        model.ToggleSaved();
        model.ToggleSaved();
        first.SetException(Failure());
        _context.Drain();
        Assert.True(Content(model)?.IsSaved);
        Assert.Null(_toasts.Message);
    }

    [Fact]
    public void SubscribingUsesTheChannelIdAndRevertsOnFailure()
    {
        EntityViewModel model = Loaded(
            Stub with
            {
                Artist = (_, _) => Task.FromResult(Artist()),
                Subscribe = (id, subscribed) =>
                {
                    _calls.Add($"{id} {subscribed}");
                    return _calls.Count == 2 ? throw Failure() : Task.CompletedTask;
                },
            },
            new EntityKind.Artist("UCpage"));
        model.ToggleSubscribed();
        Assert.True(Content(model)?.IsSubscribed);
        _context.Drain();
        model.ToggleSubscribed();
        _context.Drain();
        Assert.Equal("Couldn't update the subscription", _toasts.Message);
        Assert.Equal(["UCchan True", "UCchan False"], _calls);
        Assert.True(Content(model)?.IsSubscribed);
    }

    [Fact]
    public void AddingASuggestionRemovesItAndToasts()
    {
        EntityViewModel model = WithSuggestions(Playlist(["a"], sections: "s1", owned: true), ["x", "y"], (id, edits) =>
        {
            string videoId = ((PlaylistEdit.Add)edits[0]).VideoId.RawValue;
            _calls.Add($"{id} {videoId}");
            return videoId == "y" ? throw Failure() : AddedRows(edits, "s");
        });
        model.Add(Song("y"));
        _context.Drain();
        Assert.Equal("Couldn't add to the playlist", _toasts.Message);
        Assert.Equal(2, Content(model)?.Sections[0].Items.Count);
        model.Add(Song("x"));
        _context.Drain();
        Assert.Equal([Item("y")], Content(model)!.Sections[0].Items);
        Assert.Equal("Added to playlist", _toasts.Message);
        Assert.Equal(["VLPL1 y", "VLPL1 x"], _calls);
        Assert.Equal(["a", "x"], TrackIds(model));
        Assert.Equal("sx", Content(model)?.Tracks[^1].PlaylistSetVideoId);
    }

    [Fact]
    public void AFailedAddLeavesTracksAndSuggestionUnchanged()
    {
        EntityViewModel model = WithSuggestions(Playlist(["a"], sections: "s1", owned: true), ["x"], (_, _) => throw Failure());
        model.Add(Song("x"));
        _context.Drain();
        Assert.NotNull(_toasts.Message);
        Assert.Equal(["a"], TrackIds(model));
        Assert.Equal(1, Content(model)?.Sections[0].Items.Count);
    }

    [Fact]
    public void ARowAddedFromSuggestionsCanBeRemovedBySetVideoId()
    {
        EntityViewModel model = WithSuggestions(
            Playlist(["a"], sections: "s1", owned: true), ["x"], (_, edits) => AddedRows(edits, "s"));
        model.Add(Song("x"));
        _context.Drain();
        Assert.Equal(["a", "x"], TrackIds(model));
        model.RemoveRows(["sx"]);
        Assert.Equal(["a"], TrackIds(model));
    }

    [Fact]
    public void AddingADuplicateSuggestionLeavesTheTracks()
    {
        EntityViewModel model = WithSuggestions(Playlist(["a", "x"], sections: "s1", owned: true), ["x"], (_, _) => NoRows());
        EntityLoadKey key = model.LoadKey;
        model.Add(Song("x"));
        _context.Drain();
        Assert.NotNull(_toasts.Message);
        Assert.Equal(0, Content(model)?.Sections[0].Items.Count);
        Assert.Equal(["a", "x"], TrackIds(model));
        Assert.Equal(key, model.LoadKey);
    }

    [Fact]
    public void AnUnreadableAddResponseReloadsThePage()
    {
        EntityViewModel model = WithSuggestions(Playlist(["a"], sections: "s1", owned: true), ["x"], (_, _) => NoRows());
        EntityLoadKey key = model.LoadKey;
        model.Add(Song("x"));
        _context.Drain();
        Assert.NotNull(_toasts.Message);
        Assert.NotEqual(key, model.LoadKey);
    }

    [Fact]
    public void ARowAlreadyLoadedIsNotAppendedTwice()
    {
        EntityViewModel model = WithSuggestions(
            Playlist(["a"], sections: "s1", owned: true), ["x"], (_, edits) => AddedRows(edits, "s"));
        model.Add(Song("x"));
        _context.Drain();
        Assert.Equal(["a", "x"], TrackIds(model));
        _toasts.Reset();
        model.Add(Song("x"));
        _context.Drain();
        Assert.NotNull(_toasts.Message);
        Assert.Equal(["a", "x"], TrackIds(model));
    }

    [Fact]
    public void CancelInFlightDropsALateResponse()
    {
        TaskCompletionSource<PlaylistPage> answer = new();
        EntityViewModel model = Loaded(Stub with { Playlist = (_, _) => answer.Task });
        model.CancelInFlight();
        answer.SetResult(Playlist());
        _context.Drain();
        Assert.IsType<EntityState.Loading>(model.State);
    }

    [Fact]
    public void ShareUrlsFollowThePageKind()
    {
        EntityLoader loader = Stub with
        {
            Album = (target, _) => Task.FromResult(Album(audio: target.BrowseId == "MPREb1" ? "OLAK1" : null)),
            Artist = (_, _) => Task.FromResult(Artist()),
            Playlist = (_, _) => Task.FromResult(Playlist()),
        };
        Assert.Equal("https://music.youtube.com/playlist?list=OLAK1", Loaded(loader, AlbumKind).ShareUrl?.AbsoluteUri);
        Assert.Equal("https://music.youtube.com/channel/UC1", Loaded(loader, new EntityKind.Artist("UC1")).ShareUrl?.AbsoluteUri);
        Assert.Equal("https://music.youtube.com/playlist?list=PL1", Loaded(loader).ShareUrl?.AbsoluteUri);
        Assert.Null(Loaded(loader, new EntityKind.Playlist("VLLM")).ShareUrl);
        Assert.Null(Loaded(loader, new EntityKind.Album(new BrowseTarget("MPREb2"))).ShareUrl);
    }

    [Fact]
    public void SaveIsHiddenForLikedMusicAndOwnPlaylists()
    {
        EntityLoader loader = Stub with { Playlist = (id, _) => Task.FromResult(Playlist(owned: id == "VLOWN")) };
        Assert.False(Loaded(loader, new EntityKind.Playlist("VLLM")).CanSave);
        EntityViewModel own = Loaded(loader, new EntityKind.Playlist("VLOWN"));
        Assert.False(own.CanSave);
        Assert.True(own.CanAddSuggestions);
        EntityViewModel other = Loaded(loader);
        Assert.True(other.CanSave);
        Assert.False(other.CanAddSuggestions);
    }

    [Fact]
    public void APlaylistWithoutAPlayButtonPlaysItsOwnId()
    {
        EntityViewModel model = Loaded(Lists(Playlist()), new EntityKind.Playlist("VLOLAK1"));
        Assert.Equal(new WatchTarget(PlaylistId: PlaylistId.Create("OLAK1")), model.PlayTarget);
        Assert.Equal(new WatchTarget(PlaylistId: PlaylistId.Create("OLAK1")), model.ShuffleTarget);
    }

    [Fact]
    public void StoreCachesResetsAndPropagatesReadiness()
    {
        BrowseStore store = Store(Stub);
        Route route = new Route.Album("MPREb1");
        EntityViewModel? model = store.EntityModelFor(route);
        Assert.NotNull(model);
        Assert.Same(model, store.EntityModelFor(route));
        Assert.Null(store.EntityModelFor(new Route.History()));
        store.SetReady(false);
        Assert.False(model.IsReady);
        store.Reset();
        Assert.NotSame(model, store.EntityModelFor(route));
    }

    [Fact]
    public void ResetBumpsTheStoreGeneration()
    {
        BrowseStore store = Store(Stub);
        int before = store.Generation;
        store.Reset();
        Assert.Equal(before + 1, store.Generation);
    }

    [Fact]
    public void ARetiredModelIgnoresLateResultsAndMutations()
    {
        TaskCompletionSource<PlaylistPage> answer = new();
        EntityViewModel model = Loaded(Stub with
        {
            Playlist = (_, _) => answer.Task,
            Save = (id, _) =>
            {
                _calls.Add(id);
                return Task.CompletedTask;
            },
        });
        model.CancelInFlight();
        answer.SetResult(Playlist());
        _context.Drain();
        Load(model);
        model.ToggleSaved();
        model.Add(Song("z"));
        _context.Drain();
        Assert.IsType<EntityState.Loading>(model.State);
        Assert.Empty(_calls);
    }

    [Fact]
    public void SavingAPlaylistReportsTheChangeOnlyAfterSuccess()
    {
        TaskCompletionSource answer = new();
        EntityViewModel model = Loaded(Lists(Playlist()) with { Save = (_, _) => answer.Task });
        model.ToggleSaved();
        _context.Drain();
        Assert.Empty(_changes);
        answer.SetResult();
        _context.Drain();
        Assert.Equal([new LibraryChange.Playlist(new Playlist("VLPL1", "P"), true)], _changes);
    }

    [Fact]
    public void SavingAnAlbumReportsAnAlbumChange()
    {
        EntityViewModel model = Loaded(Stub with { Album = (_, _) => Task.FromResult(Album()) }, AlbumKind);
        model.ToggleSaved();
        _context.Drain();
        Assert.Equal([new LibraryChange.Album("MPREb1", true)], _changes);
    }

    [Fact]
    public void ACardChangeWinsOverAnInFlightHeaderToggleFailure()
    {
        TaskCompletionSource answer = new();
        EntityViewModel model = Loaded(Lists(Playlist()) with { Save = (_, _) => answer.Task });
        model.ToggleSaved();
        model.LibraryChanged(isSaved: true);
        answer.SetException(Failure());
        _context.Drain();
        Assert.True(Content(model)?.IsSaved);
    }

    [Fact]
    public void AFailedSaveReportsNothing()
    {
        EntityViewModel model = Loaded(Lists(Playlist()) with { Save = (_, _) => throw Failure() });
        model.ToggleSaved();
        _context.Drain();
        Assert.NotNull(_toasts.Message);
        Assert.Empty(_changes);
    }

    [Fact]
    public void ADeletedPlaylistIsNotAvailableAndCannotBeEdited()
    {
        EntityViewModel model = Loaded(Lists(Playlist()) with
        {
            Save = (id, _) =>
            {
                _calls.Add(id);
                return Task.CompletedTask;
            },
        });
        model.PlaylistRemoved(isDeleted: true);
        Assert.IsType<EntityState.NotAvailable>(model.State);
        model.ToggleSaved();
        model.Add(Song("z"));
        _context.Drain();
        Assert.Empty(_calls);
    }

    [Fact]
    public void ARemovedPlaylistShowsAsUnsaved()
    {
        EntityViewModel model = Loaded(Lists(Playlist(saved: true)));
        model.PlaylistRemoved(isDeleted: false);
        Assert.False(Content(model)?.IsSaved);
    }

    [Fact]
    public void StoreForwardsAPlaylistSaveAndRemovalToTheSidebarChannel()
    {
        BrowseStore store = Store(Lists(Playlist()));
        EntityViewModel model = store.EntityModelFor(new Route.Playlist("VLPL1"))!;
        Load(model);
        model.ToggleSaved();
        _context.Drain();
        Assert.True(store.LastPlaylistChange?.IsSaved);
        int? first = store.LastPlaylistChange?.Id;
        model.ToggleSaved();
        _context.Drain();
        Assert.NotEqual(first, store.LastPlaylistChange?.Id);
        store.PlaylistRemoved("VLPL1", isDeleted: true);
        Assert.IsType<EntityState.NotAvailable>(model.State);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public void APageAskedForTwiceIsAppliedOnce(bool scrollAnswersFirst, bool lateOneFails)
    {
        List<TaskCompletionSource<Page<Track>>> asked = [];
        EntityViewModel model = Loaded(Lists(Playlist(["a"], "t1")) with
        {
            MoreTracks = (token, _) =>
            {
                if (token != "t1")
                {
                    return Songs(["c"]);
                }

                asked.Add(new TaskCompletionSource<Page<Track>>());
                return asked[^1].Task;
            },
        });
        LoadMore(model);
        Task<RateAllList> all = model.AllTrackIdsAsync(TestContext.Current.CancellationToken);
        _context.Drain();
        Assert.Equal(2, asked.Count);
        (TaskCompletionSource<Page<Track>> early, TaskCompletionSource<Page<Track>> late) =
            scrollAnswersFirst ? (asked[0], asked[1]) : (asked[1], asked[0]);
        early.SetResult(new Page<Track>([Song("b")], "t2"));
        _context.Drain();
        if (scrollAnswersFirst)
        {
            Assert.Equal(2, TrackIds(model).Length);
        }

        if (lateOneFails)
        {
            late.SetException(new TimeoutException());
        }
        else
        {
            late.SetResult(new Page<Track>([Song("b")], "t2"));
        }

        Assert.Equal(Rated(["a", "b", "c"]), Result(all));
        Assert.Equal(["a", "b", "c"], TrackIds(model));
        Assert.Equal(BrowsePaging.Done, Paging(model));
    }

    [Fact]
    public void DislikeAllReplacingLikeAllMidPageStillRatesTheWholeList()
    {
        TaskCompletionSource first = new();
        int calls = 0;
        EntityViewModel model = Loaded(Lists(Playlist(["a"], "t1")) with
        {
            MoreTracks = async (_, cancellationToken) =>
            {
                if (++calls == 1)
                {
                    await first.Task;
                    cancellationToken.ThrowIfCancellationRequested();
                }

                return await Songs(["b"]);
            },
        });
        List<string> rated = [];
        List<LibraryNotice> notices = [];
        LibraryService library = new(() => true, (id, rating) =>
        {
            rated.Add($"{id} {rating}");
            return Task.CompletedTask;
        })
        {
            OnNotice = notices.Add,
        };
        library.RateAll(Rating.Like, model.AllTrackIdsAsync);
        _context.Drain();
        Assert.Equal(1, calls);
        library.RateAll(Rating.Dislike, model.AllTrackIdsAsync);
        _context.Drain();
        first.SetResult();
        _context.Drain();
        Assert.Equal(["a Dislike", "b Dislike"], rated);
        Assert.Equal([new LibraryNotice.RatedAll(Rating.Dislike, 2, 2, null)], notices);
    }

    [Fact]
    public void AllTrackIdsPagesToTheEnd() => Assert.Equal(
        Rated(["a", "b", "c"]),
        AllTrackIds(Loaded(Lists(Playlist(next: "t1")) with { MoreTracks = (_, _) => Songs(["c", "a"]) })));

    [Fact]
    public void AllTrackIdsIsEmptyWhenRetiredWhilePaging()
    {
        EntityViewModel? model = null;
        model = Loaded(Lists(Playlist(next: "t1")) with
        {
            MoreTracks = (_, _) =>
            {
                model!.CancelInFlight();
                return Songs(["c"]);
            },
        });
        Assert.Empty(AllTrackIds(model).Ids);
    }

    [Fact]
    public void AllTrackIdsKeepsTheLoadedSongsWhenAPageIsRateLimited() => Assert.Equal(
        Rated(["a", "b"], isComplete: false),
        AllTrackIds(Loaded(Lists(Playlist(next: "t1")) with { MoreTracks = (_, _) => throw Rejected(RemoteFailure.RateLimited) })));

    [Fact]
    public void AllTrackIdsThrowsWhenTheSessionWasRejected()
    {
        EntityViewModel model = Loaded(
            Lists(Playlist(next: "t1")) with { MoreTracks = (_, _) => throw Rejected(RemoteFailure.Unauthorized) });
        Assert.Throws<RemoteFailureException>(() => AllTrackIds(model));
    }

    [Theory]
    [InlineData(RemoteFailure.SessionEnded)]
    [InlineData(RemoteFailure.Unauthorized)]
    public void ARejectedSaveSpeaksOnlyWhenTheSessionSurvived(RemoteFailure failure)
    {
        EntityViewModel model = Loaded(Lists(Playlist()) with { Save = (_, _) => throw Rejected(failure) });
        model.ToggleSaved();
        _context.Drain();
        Assert.False(Content(model)?.IsSaved);
        Assert.Equal(failure == RemoteFailure.SessionEnded, _toasts.Message is null);
    }

    [Fact]
    public void LoadsAllPagesPlaylistTracksToTheEnd()
    {
        EntityViewModel model = Loaded(Lists(Playlist(["a"], "t1")) with
        {
            MoreTracks = (token, _) =>
            {
                _calls.Add(token);
                return token == "t1" ? Songs(["b"], "t2") : Songs(["c"]);
            },
        });
        model.LoadsAll = true;
        _context.Drain();
        Assert.Equal(BrowsePaging.Done, Paging(model));
        Assert.Equal(["a", "b", "c"], TrackIds(model));
        Assert.Equal(["t1", "t2"], _calls);
    }

    [Fact]
    public void LoadsAllStopsOnFailureAndResumesWhenTheNetworkReturns()
    {
        EntityViewModel model = Loaded(Lists(Playlist(["a"], "t1")) with
        {
            MoreTracks = (token, _) =>
            {
                _calls.Add(token);
                return _calls.Count == 1 ? throw Failure() : Songs(["b"]);
            },
        });
        model.LoadsAll = true;
        _context.Drain();
        Assert.Equal(BrowsePaging.Failed, Paging(model));
        model.ReloadIfFailed();
        _context.Drain();
        Assert.Equal(BrowsePaging.Done, Paging(model));
        Assert.Equal(["a", "b"], TrackIds(model));
    }

    [Fact]
    public void ClearingLoadsAllRequestsNothingMore()
    {
        TaskCompletionSource<Page<Track>> answer = new();
        EntityViewModel model = Loaded(Lists(Playlist(["a"], "t1")) with
        {
            MoreTracks = (token, _) =>
            {
                _calls.Add(token);
                return answer.Task;
            },
        });
        model.LoadsAll = true;
        model.LoadsAll = false;
        answer.SetResult(new Page<Track>([Song("b")], "t2"));
        _context.Drain();
        Assert.Equal(BrowsePaging.Idle, Paging(model));
        Assert.Equal(2, TrackIds(model).Length);
        Assert.Equal(["t1"], _calls);
    }

    private EntityViewModel WithSuggestions(
        PlaylistPage page, string[] suggestions, Func<string, IReadOnlyList<PlaylistEdit>, Task<IReadOnlyList<AddedPlaylistRow>>> edit)
    {
        EntityViewModel model = Loaded(Lists(page) with { Sections = (_, _) => Suggestions(suggestions), Edit = edit });
        model.LoadSections();
        _context.Drain();
        Assert.Equal(1, Content(model)?.Sections.Count);
        return model;
    }

    private BrowseStore Store(EntityLoader loader) => new(
        new BrowseLoader((_, _) => throw Failure(), (_, _) => throw Failure()),
        SearchTestLoader.Stub,
        loader,
        LibraryTestLoader.Stub,
        _toasts,
        Strings,
        () => true,
        () => null,
        new Preferences(new InMemorySettingsStore()));
}
