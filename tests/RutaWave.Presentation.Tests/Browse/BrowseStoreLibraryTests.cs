using RutaWave.AppSettings;
using RutaWave.Music.Catalog;
using RutaWave.Music.Library;
using RutaWave.Music.SharedKernel;
using RutaWave.Music.Tests.Library;
using RutaWave.Presentation.Browse;
using RutaWave.Presentation.Entity;
using RutaWave.Presentation.Library;
using RutaWave.Presentation.Navigation;
using RutaWave.Presentation.Shell;
using RutaWave.Presentation.Tests.Entity;
using RutaWave.Presentation.Tests.Library;
using RutaWave.Presentation.Tests.Search;
using Xunit;

namespace RutaWave.Presentation.Tests.Browse;

/// <summary>Port of the macOS <c>BrowseStoreLibraryTests</c>; answers wait on task sources where those tests sleep.</summary>
public sealed class BrowseStoreLibraryTests : IDisposable
{
    private static readonly MusicItem Album =
        new MusicItem.AlbumItem(new Album("MPREb1", "A", PlayTarget: new WatchTarget(PlaylistId: PlaylistId.Create("OLAK1"))));
    private static readonly Playlist Playlist = new("VLPL1", "P");

    private readonly SingleThreadedContext _context = SingleThreadedContext.Install();
    private readonly ToastCenter _toasts = new();
    private readonly List<string> _sent = [];

    public void Dispose() => _context.Dispose();

    /// <param name="answer">Given the number of the request.</param>
    private BrowseStore Store(Func<int, Task>? answer = null, bool signedIn = true, LibraryLoader? library = null, EntityLoader? entities = null) => new(
        new BrowseLoader((_, _) => throw EntityPages.Failure(), (_, _) => throw EntityPages.Failure()),
        SearchTestLoader.Stub,
        (entities ?? EntityPages.Stub) with
        {
            Save = (id, isSaved) =>
            {
                _sent.Add($"{id}:{isSaved}");
                return answer?.Invoke(_sent.Count) ?? Task.CompletedTask;
            },
        },
        library ?? LibraryTestLoader.Stub,
        _toasts,
        EntityPages.Strings,
        () => signedIn,
        () => null,
        new Preferences(new InMemorySettingsStore()));

    private void SetSaved(BrowseStore store, MusicItem item, bool isSaved)
    {
        _ = store.SetSavedAsync(item, isSaved);
        _context.Drain();
    }

    private static bool? Override(BrowseStore store) => store.AlbumOverrides.TryGetValue("MPREb1", out bool isSaved) ? isSaved : null;

    [Theory]
    [InlineData(RemoteFailure.SessionEnded, null)]
    [InlineData(RemoteFailure.Unauthorized, "Couldn't update your library")]
    public void ARejectedSaveSpeaksOnlyWhenTheSessionSurvived(RemoteFailure failure, string? message)
    {
        BrowseStore store = Store(_ =>
        {
            _toasts.Reset();
            throw new RemoteFailureException(failure);
        });
        SetSaved(store, Album, true);
        Assert.Equal(message, _toasts.Message);
        Assert.Null(Override(store));
    }

    [Theory]
    [InlineData(false, RemoteFailure.SessionEnded)]
    [InlineData(false, RemoteFailure.Unauthorized)]
    [InlineData(true, RemoteFailure.SessionEnded)]
    [InlineData(true, RemoteFailure.Unauthorized)]
    public void ARejectedUndoOrRedoSpeaksOnlyWhenTheSessionSurvived(bool redo, RemoteFailure failure)
    {
        BrowseStore store = Store(count => count == (redo ? 3 : 2) ? throw new RemoteFailureException(failure) : Task.CompletedTask);
        SetSaved(store, Album, true);
        _toasts.UndoHistory.Undo();
        _context.Drain();
        if (redo)
        {
            _toasts.UndoHistory.Redo();
            _context.Drain();
        }

        string message = redo ? "Couldn't redo" : "Couldn't undo";
        Assert.Equal(failure != RemoteFailure.SessionEnded, _toasts.Message == message);
        Assert.Equal(!redo, Override(store));
    }

    [Fact]
    public void SavingAnAlbumSendsItsAudioPlaylistAndOffersUndo()
    {
        BrowseStore store = Store();
        SetSaved(store, Album, true);
        Assert.Equal(["OLAK1:True"], _sent);
        Assert.True(Override(store));
        Assert.True(_toasts.Toast?.HasUndo);
    }

    [Fact]
    public void UndoSendsTheInverse()
    {
        BrowseStore store = Store();
        SetSaved(store, Album, true);
        _toasts.Undo();
        _context.Drain();
        Assert.Equal(["OLAK1:True", "OLAK1:False"], _sent);
        Assert.False(Override(store));
    }

    [Fact]
    public void AFailureRevertsTheOverrideAndShowsAnError()
    {
        BrowseStore store = Store(_ => throw EntityPages.Failure());
        SetSaved(store, Album, true);
        Assert.Null(Override(store));
        Assert.NotNull(_toasts.Toast);
        Assert.False(_toasts.Toast.HasUndo);
    }

    [Fact]
    public void RemovingAPlaylistUpdatesTheSidebarChange()
    {
        BrowseStore store = Store();
        SetSaved(store, new MusicItem.PlaylistItem(Playlist), false);
        Assert.Equal(["PL1:False"], _sent);
        Assert.Equal(new PlaylistChange(Playlist, false, 1), store.LastPlaylistChange);
    }

    [Fact]
    public void AResetBeforeTheResponseLeavesNothing()
    {
        TaskCompletionSource answer = new();
        BrowseStore store = Store(_ => answer.Task);
        SetSaved(store, Album, true);
        store.Reset();
        answer.SetResult();
        _context.Drain();
        Assert.Null(_toasts.Toast);
        Assert.Empty(store.AlbumOverrides);
    }

    [Fact]
    public void AGuestSendsNothing()
    {
        SetSaved(Store(signedIn: false), Album, true);
        Assert.Empty(_sent);
    }

    [Fact]
    public void AnAccountSwitchShowsNothingFromTheOldLibraryEvenIfItsResponseLandsLate()
    {
        TaskCompletionSource<LibraryPage> answer = new();
        BrowseStore store = Store(library: LibraryTestLoader.Stub with { Page = (_, _) => answer.Task });
        LibraryViewModel old = store.Library;
        _ = old.LoadAsync(cancellationToken: TestContext.Current.CancellationToken);
        store.Reset();
        answer.SetResult(new LibraryPage([], [], new Page<MusicItem>([new MusicItem.PlaylistItem(Playlist)], null)));
        _context.Drain();
        Assert.NotSame(old, store.Library);
        Assert.IsType<LibraryState.Loading>(old.State);
        Assert.IsType<LibraryState.Loading>(store.Library.State);
    }

    // ---- Windows: the shell follows an event instead of a property ----

    [Fact]
    public void ASaveAnnouncesThePlaylistAndReloadsTheLibrary()
    {
        BrowseStore store = Store();
        List<PlaylistChange?> announced = [];
        store.PlaylistsChanged += (_, e) => announced.Add(e.Change);
        LibraryLoadKey before = store.Library.LoadKey;
        SetSaved(store, new MusicItem.PlaylistItem(Playlist), true);
        Assert.Equal([new PlaylistChange(Playlist, true, 1)], announced);
        Assert.NotEqual(before, store.Library.LoadKey);
    }

    [Fact]
    public void ARenameAnnouncesThatTheListsAreStale()
    {
        int edits = 0;
        BrowseStore store = Store(entities: EntityPages.Stub with
        {
            Playlist = (_, _) => Task.FromResult(EntityPages.OwnPlaylist(["a"])),
            Edit = (_, _) =>
            {
                edits++;
                return EntityPages.NoRows();
            },
        });
        EntityViewModel model = Assert.IsType<EntityViewModel>(store.EntityModelFor(new Route.Playlist("VLPL1")));
        _ = model.LoadAsync(cancellationToken: TestContext.Current.CancellationToken);
        _context.Drain();
        List<PlaylistChange?> announced = [];
        store.PlaylistsChanged += (_, e) => announced.Add(e.Change);
        LibraryLoadKey before = store.Library.LoadKey;
        _ = model.EditDetailsAsync((model.EditDraft ?? new NewPlaylistDraft()) with { Title = "Renamed" });
        _context.Drain();
        Assert.Equal([null], announced);
        Assert.NotEqual(before, store.Library.LoadKey);
        _toasts.Undo();
        _context.Drain();
        Assert.Equal(2, edits);
        Assert.Equal([null, null], announced);
    }

    [Fact]
    public void ARemovedPlaylistLeavesTheLibrary()
    {
        BrowseStore store = Store(library: LibraryTestLoader.Stub with
        {
            Page = (_, _) => Task.FromResult(new LibraryPage([], [], new Page<MusicItem>([new MusicItem.PlaylistItem(Playlist)], null))),
        });
        _ = store.Library.LoadAsync(cancellationToken: TestContext.Current.CancellationToken);
        _context.Drain();
        store.PlaylistRemoved("VLPL1", isDeleted: true);
        Assert.Empty(Assert.IsType<LibraryState.Loaded>(store.Library.State).Content.Items);
    }

    [Fact]
    public void AChangeInTheLibraryReloadsThePodcasts()
    {
        BrowseStore store = Store();
        int key = store.Podcasts.LoadKey;
        SetSaved(store, new MusicItem.PlaylistItem(Playlist), true);
        Assert.NotEqual(key, store.Podcasts.LoadKey);
    }

    [Fact]
    public void AnAccountSwitchStartsThePodcastsAgain()
    {
        int loads = 0;
        BrowseStore store = Store(library: LibraryTestLoader.Stub with
        {
            EpisodesForLater = _ =>
            {
                loads++;
                return Task.FromResult(new Page<Episode>([], null));
            },
        });
        PodcastsViewModel old = store.Podcasts;
        store.Reset();
        Assert.NotSame(old, store.Podcasts);
        _ = old.LoadAsync(cancellationToken: TestContext.Current.CancellationToken);
        _context.Drain();
        Assert.Equal(0, loads);
    }
}
