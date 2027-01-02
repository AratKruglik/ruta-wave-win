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

/// <summary>Port of the macOS <c>LikedMusicRemovalTests</c> and <c>LikedMusicWiringTests</c>.</summary>
public sealed class LikedMusicTests : IDisposable
{
    private static readonly EntityKind LikedKind = new EntityKind.Playlist(Route.LikedMusicBrowseId);
    private static readonly Route LikedRoute = new Route.Playlist(Route.LikedMusicBrowseId);

    private readonly SingleThreadedContext _context = SingleThreadedContext.Install();
    private readonly ToastCenter _toasts = new();
    private readonly List<string> _sent = [];
    private readonly List<LibraryNotice> _notices = [];
    private readonly List<TaskCompletionSource> _held = [];
    private readonly LibraryService _library;

    public LikedMusicTests() => _library = new LibraryService(() => true, (id, rating) =>
    {
        _sent.Add($"{id} {rating}");
        _held.Add(new TaskCompletionSource());
        return _held[^1].Task;
    })
    {
        OnNotice = _notices.Add,
    };

    public static TheoryData<string, string?> HeaderCounts { get; } = new()
    {
        { "117 songs • 7+ hours", "116 songs • 7+ hours" },
        { "1,234 songs • 80+ hours", "1,233 songs • 80+ hours" },
        { "2 songs", "1 song" },
        { "1.2K songs • 80+ hours", null },
    };

    public static TheoryData<string, string?> ServerCounts { get; } = new()
    {
        { "1.234 songs", "1233" },
        { "1 234 songs", "1233" },
        { "1\u00A0234 songs", "1233" },
        { "1\u202F234 songs", "1233" },
        { "1234 songs", "1233" },
        { "12,345,678 songs", "12345677" },
        { "117\u00A0пісень • понад 7 годин", "116" },
        { "1 song", "0" },
        { "1000+ songs", null },
        { "7+ hours", null },
        { "songs", null },
    };

    private UndoHistory Undo => _toasts.UndoHistory;

    public void Dispose() => _context.Dispose();

    private static VideoId Id(string id) => VideoId.Create(id);

    /// <summary>Each rating request waits until the test answers it.</summary>
    private void Answer(int request, Exception? error = null)
    {
        _context.Drain();
        if (error is null)
        {
            _held[request].SetResult();
        }
        else
        {
            _held[request].SetException(error);
        }

        _context.Drain();
    }

    private void Unlike(string id, int request = 0)
    {
        _library.Rate(Id(id), Rating.Indifferent);
        Answer(request);
    }

    private EntityViewModel Liked(
        string[]? ids = null, string count = "117 songs • 7+ hours", string? next = null, Func<string, Task<Page<Track>>>? more = null)
    {
        PlaylistPage page = EntityPages.Liked(ids ?? ["a", "b", "c"], count, next);
        EntityLoader loader = Stub with { Playlist = (_, _) => Task.FromResult(page) };
        EntityViewModel model = Model(
            more is null ? loader : loader with { MoreTracks = (token, _) => more(token) }, LikedKind, toasts: _toasts, library: _library);
        Load(model);
        return model;
    }

    private void Load(EntityViewModel model)
    {
        _ = model.LoadAsync(cancellationToken: TestContext.Current.CancellationToken);
        _context.Drain();
    }

    private static BrowsePaging? VisiblePaging(EntityViewModel model) => (model.VisibleState as EntityState.Loaded)?.Content.Paging;

    private static string? Count(EntityViewModel model) =>
        Content(model)?.Page is EntityPage.Playlist { Value: var page } ? model.SecondSubtitle(page.Header) : null;

    [Theory]
    [InlineData(Rating.Indifferent)]
    [InlineData(Rating.Dislike)]
    public void TheRowLeavesBeforeTheServerAnswers(Rating rating)
    {
        EntityViewModel model = Liked();
        Assert.Equal("117 songs • 7+ hours", Count(model));
        _library.Rate(Id("b"), rating);
        Assert.Equal(["a", "c"], VisibleIds(model));
        Assert.Equal("116 songs • 7+ hours", Count(model));
        Assert.Null(_toasts.Message);
        Answer(0);
        Assert.Equal(["a", "c"], VisibleIds(model));
        Assert.Equal("Removed from Liked music", _toasts.Message);
        Assert.True(_toasts.Toast?.HasUndo);
        Assert.Equal("Remove from Liked Music", Undo.UndoActionName);
    }

    [Fact]
    public void APageThatIsNotOnScreenDropsTheRowWithoutAToast()
    {
        EntityViewModel model = Liked();
        model.IsOnScreen = false;
        Unlike("b");
        Assert.Equal(["a", "c"], VisibleIds(model));
        Assert.Equal("116 songs • 7+ hours", Count(model));
        Assert.Null(_toasts.Message);
        Assert.False(Undo.CanUndo);
    }

    [Fact]
    public void AFailedRemovalPutsTheRowAndTheCountBack()
    {
        EntityViewModel model = Liked();
        _library.Rate(Id("b"), Rating.Indifferent);
        Assert.Equal(["a", "c"], VisibleIds(model));
        Answer(0, Failure());
        Assert.Equal(["a", "b", "c"], VisibleIds(model));
        Assert.Equal("117 songs • 7+ hours", Count(model));
        Assert.Equal([new LibraryNotice.RatingFailed()], _notices);
        Assert.Null(_toasts.Message);
        Assert.False(Undo.CanUndo);
    }

    [Fact]
    public void OnlyTheFailedRemovalComesBack()
    {
        EntityViewModel model = Liked();
        _library.Rate(Id("b"), Rating.Indifferent);
        _library.Rate(Id("c"), Rating.Indifferent);
        Assert.Equal(["a"], VisibleIds(model));
        Answer(0, Failure());
        Answer(1);
        Assert.Equal(["a", "b"], VisibleIds(model));
        Assert.Equal("116 songs • 7+ hours", Count(model));
    }

    [Fact]
    public void AnEndedSessionPutsTheRowBackQuietly()
    {
        EntityViewModel model = Liked();
        _library.Rate(Id("b"), Rating.Indifferent);
        Assert.Equal(["a", "c"], VisibleIds(model));
        Answer(0, new RemoteFailureException(RemoteFailure.SessionEnded));
        Assert.Equal(["a", "b", "c"], VisibleIds(model));
        Assert.Empty(_notices);
        Assert.Null(_toasts.Message);
    }

    [Theory]
    [InlineData(Rating.Indifferent)]
    [InlineData(Rating.Dislike)]
    public void UndoLikesAgainAndRedoRemovesAgainWithOneEntry(Rating rating)
    {
        EntityViewModel model = Liked();
        _library.Rate(Id("b"), rating);
        Answer(0);
        Undo.Undo();
        Answer(1);
        Assert.Equal("b Like", _sent[^1]);
        Assert.Equal(["a", "b", "c"], VisibleIds(model));
        Assert.Equal("117 songs • 7+ hours", Count(model));
        Assert.True(Undo.CanRedo);
        Undo.Redo();
        Assert.Equal(["a", "c"], VisibleIds(model));
        Answer(2);
        Assert.Equal($"b {rating}", _sent[^1]);
        Assert.True(Undo.CanUndo);
        Undo.Undo();
        Assert.False(Undo.CanUndo);
        Answer(3);
    }

    [Fact]
    public void LikingAgainElsewhereBringsTheRowBackOnce()
    {
        EntityViewModel model = Liked();
        Unlike("b");
        Assert.Equal(["a", "c"], VisibleIds(model));
        _library.Rate(Id("b"), Rating.Like);
        Assert.Equal(["a", "b", "c"], VisibleIds(model));
        Answer(1);
        Undo.Undo();
        Answer(2);
        Assert.Equal(["a", "b", "c"], VisibleIds(model));
        Assert.Equal("117 songs • 7+ hours", Count(model));
    }

    [Fact]
    public void AFailedUndoRemovesTheRowAgain()
    {
        EntityViewModel model = Liked();
        Unlike("b");
        Undo.Undo();
        _context.Drain();
        Assert.Equal(["a", "b", "c"], VisibleIds(model));
        Answer(1, Failure());
        Assert.Equal(["a", "c"], VisibleIds(model));
        Assert.Equal("116 songs • 7+ hours", Count(model));
        Assert.Equal([new LibraryNotice.RatingFailed()], _notices);
    }

    [Fact]
    public void ASongLikedElsewhereIsNotAdded()
    {
        EntityViewModel model = Liked();
        Unlike("b");
        _library.Rate(Id("z"), Rating.Like);
        Answer(1);
        Assert.Equal(["a", "c"], VisibleIds(model));
        Assert.Equal("116 songs • 7+ hours", Count(model));
    }

    [Theory]
    [MemberData(nameof(HeaderCounts))]
    public void TheHeaderCountFollowsTheList(string header, string? afterRemoval)
    {
        EntityViewModel model = Liked(count: header);
        Assert.Equal(header, Count(model));
        Unlike("b");
        Assert.Equal(afterRemoval, Count(model));
        _library.Rate(Id("b"), Rating.Like);
        Assert.Equal(header, Count(model));
        Answer(1);
    }

    [Fact]
    public void RemovingEveryRowLeavesAnEmptyFinishedList()
    {
        EntityViewModel model = Liked(["a", "b"], "2 songs");
        Unlike("a");
        Unlike("b", 1);
        Assert.Empty(VisibleIds(model));
        Assert.Equal(BrowsePaging.Done, VisiblePaging(model));
    }

    [Fact]
    public void ASongUnlikedBeforeItsPageLoadsStaysAway()
    {
        EntityViewModel model = Liked(count: "5 songs", next: "t1", more: _ => Songs(["d", "e"]));
        Unlike("d");
        model.LoadMore();
        _context.Drain();
        Assert.Equal(BrowsePaging.Done, VisiblePaging(model));
        Assert.Equal(["a", "b", "c", "e"], VisibleIds(model));
        Assert.Equal("4 songs", Count(model));
    }

    [Fact]
    public void APageOfOnlyRemovedSongsDoesNotEndTheList()
    {
        EntityViewModel model = Liked(
            count: "5 songs", next: "t1", more: token => token == "t1" ? Songs(["d"], "t2") : Songs(["e"]));
        Unlike("d");
        model.LoadMore();
        _context.Drain();
        Assert.Equal(BrowsePaging.Idle, VisiblePaging(model));
        Assert.Equal(["a", "b", "c"], VisibleIds(model));
        Assert.Equal("4 songs", Count(model));
    }

    [Fact]
    public void DislikeAllDropsOnlyTheRatedRowsWithoutUndo()
    {
        EntityViewModel model = Liked();
        _library.RateAll(Rating.Dislike, model.AllTrackIdsAsync);
        Answer(0);
        Answer(1, Failure());
        Answer(2);
        Assert.Equal(["b"], VisibleIds(model));
        Assert.Null(_toasts.Message);
        Assert.False(Undo.CanUndo);
    }

    [Fact]
    public async Task LikeAllSkipsARemovedSong()
    {
        EntityViewModel model = Liked();
        Unlike("b");
        Assert.Equal(new RateAllList([Id("a"), Id("c")]), await Result(model.AllTrackIdsAsync(TestContext.Current.CancellationToken)));
    }

    [Fact]
    public void UndoAfterThePageIsRetiredSendsNothing()
    {
        EntityViewModel model = Liked();
        Unlike("b");
        Assert.True(_toasts.Toast?.HasUndo);
        model.CancelInFlight();
        _toasts.Undo();
        _context.Drain();
        Assert.Equal(["b Indifferent"], _sent);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OverlappingRatingsKeepTheRowAndTheCountRight(bool bothFail)
    {
        EntityViewModel model = Liked();
        _library.Rate(Id("b"), Rating.Indifferent);
        Assert.Equal(["a", "c"], VisibleIds(model));
        _library.Rate(Id("b"), Rating.Like);
        if (bothFail)
        {
            Answer(0, Failure());
            Answer(1, Failure());
        }
        else
        {
            Answer(1);
            Answer(0, Failure());
        }

        Assert.Equal(["a", "b", "c"], VisibleIds(model));
        Assert.Equal("117 songs • 7+ hours", Count(model));
        Assert.Null(_toasts.Message);
        Assert.False(Undo.CanUndo);
    }

    [Fact]
    public void AFailedReLikeAfterASuccessfulUnlikeRemovesTheRowWithoutUndo()
    {
        EntityViewModel model = Liked();
        _library.Rate(Id("b"), Rating.Indifferent);
        _library.Rate(Id("b"), Rating.Like);
        Answer(0);
        Answer(1, Failure());
        Assert.Equal(["a", "c"], VisibleIds(model));
        Assert.Equal([new LibraryNotice.RatingFailed()], _notices);
        Assert.Null(_toasts.Message);
        Assert.False(Undo.CanUndo);
    }

    [Fact]
    public void QuickUnlikeThenDislikeOffersOneUndoForTheNewerRating()
    {
        EntityViewModel model = Liked();
        _library.Rate(Id("b"), Rating.Indifferent);
        _library.Rate(Id("b"), Rating.Dislike);
        Answer(1);
        Answer(0);
        Assert.Equal(["a", "c"], VisibleIds(model));
        Assert.Equal("Removed from Liked music", _toasts.Message);
        Undo.Undo();
        Assert.False(Undo.CanUndo);
        Answer(2);
        Assert.Equal("b Like", _sent[^1]);
    }

    /// <summary>Regression guard: only Liked music hides rows.</summary>
    [Fact]
    public void AnOrdinaryPlaylistKeepsAnUnlikedRow()
    {
        EntityViewModel model = Model(Stub with { Playlist = (_, _) => Task.FromResult(Playlist()) }, library: _library);
        Load(model);
        Unlike("b");
        Assert.Equal(["a", "b"], VisibleIds(model));
    }

    // ---- LikedMusicWiringTests ----

    [Fact]
    public void TheStoreHandsTheRatingsToTheLikedPageAndAnotherPlaylistLeavesThemThere()
    {
        BrowseStore store = Store();
        EntityViewModel liked = store.EntityModelFor(LikedRoute)!;
        Load(liked);
        Load(store.EntityModelFor(new Route.Playlist("VLPL1"))!);
        _library.Rate(Id("b"), Rating.Indifferent);
        Assert.Equal(["a", "c"], VisibleIds(liked));
        Answer(0);
        Assert.Equal("Removed from Liked music", _toasts.Message);
        Assert.True(_toasts.Toast?.HasUndo);
    }

    [Fact]
    public void ThePageReopenedAfterAResetGetsTheUndo()
    {
        BrowseStore store = Store();
        Load(store.EntityModelFor(LikedRoute)!);
        store.Reset();
        _library.Reset();
        _toasts.Reset();
        EntityViewModel reopened = store.EntityModelFor(LikedRoute)!;
        Load(reopened);
        Unlike("b");
        Assert.Equal(["a", "c"], VisibleIds(reopened));
        Assert.Equal("Removed from Liked music", _toasts.Message);
        Undo.Undo();
        Answer(1);
        Assert.Equal(["b Indifferent", "b Like"], _sent);
        Assert.Equal(["a", "b", "c"], VisibleIds(reopened));
    }

    // Digits only: the grouping of the rebuilt text follows the app's language.
    [Theory]
    [MemberData(nameof(ServerCounts))]
    public void TheServerCountIsReadInItsOwnFormats(string header, string? digits)
    {
        EntityViewModel model = Liked(["a", "b"], header);
        _library.Rate(Id("b"), Rating.Indifferent);
        string? first = Count(model)?.Split(" • ")[0];
        Assert.Equal(digits, first is null ? null : string.Concat(first.Where(char.IsDigit)));
        Answer(0);
    }

    [Fact]
    public void AReloadWithoutTheSongDoesNotSubtractItTwice()
    {
        int calls = 0;
        EntityViewModel model = Model(
            Stub with
            {
                Playlist = (_, _) => Task.FromResult(
                    ++calls == 1 ? EntityPages.Liked(["a", "b"], "117 songs") : EntityPages.Liked(["a"], "116 songs")),
            },
            LikedKind,
            library: _library);
        Load(model);
        Unlike("b");
        model.Retry();
        Load(model);
        Assert.Equal(2, calls);
        Assert.Equal(["a"], VisibleIds(model));
        Assert.Equal("116 songs", Count(model));
    }

    [Fact]
    public async Task LoadingEverythingPassesAPageOfHiddenSongsAndListAllSkipsThem()
    {
        EntityViewModel model = Liked(["a"], "4 songs", "t1", token => token == "t1" ? Songs(["d"], "t2") : Songs(["e"]));
        Unlike("d");
        model.LoadsAll = true;
        _context.Drain();
        Assert.Equal(BrowsePaging.Done, VisiblePaging(model));
        Assert.Equal(["a", "e"], VisibleIds(model));
        Assert.Equal(new RateAllList([Id("a"), Id("e")]), await Result(model.AllTrackIdsAsync(TestContext.Current.CancellationToken)));
    }

    // ---- Windows: the page follows property changes ----

    [Fact]
    public void ARatingAnnouncesTheVisibleRowsUntilThePageIsRetired()
    {
        EntityViewModel model = Liked();
        int changes = 0;
        model.PropertyChanged += (_, e) => changes += e.PropertyName == nameof(EntityViewModel.VisibleState) ? 1 : 0;
        _library.Rate(Id("b"), Rating.Indifferent);
        Assert.Equal(1, changes);
        model.CancelInFlight();
        _library.Rate(Id("c"), Rating.Indifferent);
        Assert.Equal(1, changes);
    }

    private BrowseStore Store() => new(
        new BrowseLoader((_, _) => throw Failure(), (_, _) => throw Failure()),
        SearchTestLoader.Stub,
        Stub with
        {
            Playlist = (id, _) => Task.FromResult(
                id == Route.LikedMusicBrowseId ? EntityPages.Liked(["a", "b", "c"], "3 songs") : Playlist()),
        },
        LibraryTestLoader.Stub,
        _toasts,
        Strings,
        () => true,
        () => null,
        new Preferences(new InMemorySettingsStore()),
        _library);

    private Task<T> Result<T>(Task<T> task)
    {
        _context.Drain();
        Assert.True(task.IsCompleted);
        return task;
    }
}
