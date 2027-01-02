using RutaWave.Music.Catalog;
using RutaWave.Music.Library;
using RutaWave.Music.SharedKernel;
using RutaWave.Music.Tests.Library;
using RutaWave.Presentation.Library;
using RutaWave.Presentation.Navigation;
using RutaWave.Presentation.NowPlaying;
using RutaWave.Presentation.Shell;
using RutaWave.Presentation.Tests.Entity;
using RutaWave.Presentation.Tests.Search;
using Xunit;

namespace RutaWave.Presentation.Tests.Shell;

/// <summary>Port of the macOS <c>SidebarModelTests</c>; answers wait on task sources where those tests sleep.</summary>
public sealed class SidebarViewModelTests : IDisposable
{
    public enum ResetKind
    {
        None,
        Sidebar,
        ToastsOnly,
    }

    public enum RejectedAction
    {
        Delete,
        RemoveFromLibrary,
        Add,
        UndoAdd,
        RedoAdd,
    }

    internal static readonly SidebarLoader Stub = new(
        _ => Lists(),
        _ => Task.FromResult(PlaylistId.Create("NEW")),
        (_, _) => EntityPages.NoRows(),
        _ => Task.CompletedTask,
        _ => Task.CompletedTask,
        _ => Task.FromResult(false));

    private readonly SingleThreadedContext _context = SingleThreadedContext.Install();
    private readonly ToastCenter _toasts = new();
    private readonly List<string> _calls = [];

    public static TheoryData<RejectedAction, RemoteFailure> Rejections => new MatrixTheoryData<RejectedAction, RemoteFailure>(
        Enum.GetValues<RejectedAction>(), [RemoteFailure.SessionEnded, RemoteFailure.Unauthorized]);

    public void Dispose() => _context.Dispose();

    private static Playlist Playlist(string id, string title = "T") => new(id, title);

    private static Task<EquatableList<Playlist>> Lists(params string[] ids) =>
        Task.FromResult<EquatableList<Playlist>>([.. ids.Select(id => Playlist(id))]);

    private static SidebarLoader Listing(params string[] ids) => Stub with { Playlists = _ => Lists(ids) };

    private static SidebarLoader Mix() =>
        Stub with { Playlists = _ => Task.FromResult<EquatableList<Playlist>>([Playlist("VL1", "Mix")]) };

    private static VideoId[] Songs(params string[] ids) => [.. ids.Select(VideoId.Create)];

    private static RemoteFailureException Rejected(RemoteFailure failure) => new(failure);

    private SidebarViewModel Model(SidebarLoader loader, bool signedIn = true) => new(loader, () => signedIn, _toasts, EntityPages.Strings);

    private SidebarViewModel Loaded(SidebarLoader loader, bool signedIn = true)
    {
        SidebarViewModel model = Model(loader, signedIn);
        Load(model);
        return model;
    }

    private void Load(SidebarViewModel model)
    {
        _ = model.LoadAsync(TestContext.Current.CancellationToken);
        _context.Drain();
    }

    private T Result<T>(Task<T> task)
    {
        _context.Drain();
        Assert.True(task.IsCompleted);
        return task.GetAwaiter().GetResult();
    }

    private void Add(SidebarViewModel model, string browseId = "VL1", params string[] ids)
    {
        _ = model.AddAsync(Songs(ids is [] ? ["a"] : ids), browseId);
        _context.Drain();
    }

    private void Undo()
    {
        _toasts.UndoHistory.Undo();
        _context.Drain();
    }

    private void Redo()
    {
        _toasts.UndoHistory.Redo();
        _context.Drain();
    }

    private static string[] Ids(SidebarViewModel model) =>
        model.State is SidebarState.Loaded { Playlists: var playlists } ? [.. playlists.Select(playlist => playlist.BrowseId)] : [];

    /// <summary>Records what is sent and answers a row for each song, numbered by the request.</summary>
    private SidebarLoader Recording() => Mix() with
    {
        Edit = (id, edits) =>
        {
            _calls.Add($"{id} {string.Join(", ", edits)}");
            return EntityPages.Rows([.. edits.OfType<PlaylistEdit.Add>().Select(add => new AddedPlaylistRow(add.VideoId, $"s{_calls.Count}"))]);
        },
    };

    [Fact]
    public void AnEndedSessionDiscardsACreateAndRollsBackARemovalWithoutAToast()
    {
        SidebarViewModel model = Loaded(Listing("VLPL1") with
        {
            Create = _ => throw Rejected(RemoteFailure.SessionEnded),
            Delete = _ => throw Rejected(RemoteFailure.SessionEnded),
        });
        Assert.IsType<PlaylistCreation.Discarded>(Result(model.CreateAsync(new NewPlaylistDraft())));
        Assert.False(Result(model.DeleteAsync("VLPL1")));
        Assert.Contains("VLPL1", Ids(model));
        Assert.Null(_toasts.Message);
    }

    [Fact]
    public void GuestLoadsEmptyList() => Assert.Empty(Assert.IsType<SidebarState.Loaded>(Loaded(Stub, signedIn: false).State).Playlists);

    [Fact]
    public void PinsLikedMusicFirstWithoutDuplicating()
    {
        SidebarViewModel model = Loaded(Listing("VLother", Route.LikedMusicBrowseId));
        Assert.Equal([Route.LikedMusicBrowseId, "VLother"], Ids(model));
    }

    [Fact]
    public void AddsLikedMusicWhenMissing() => Assert.Equal([Route.LikedMusicBrowseId, "VLother"], Ids(Loaded(Listing("VLother"))));

    [Fact]
    public void FailureShowsFailedAndRefreshFailureKeepsTheList()
    {
        Assert.IsType<SidebarState.Failed>(Loaded(Stub with { Playlists = _ => throw EntityPages.Failure() }).State);
        int calls = 0;
        SidebarViewModel second = Loaded(Stub with { Playlists = _ => ++calls > 1 ? throw EntityPages.Failure() : Lists("VL1") });
        Load(second);
        Assert.Equal(2, calls);
        Assert.Equal(["VLLM", "VL1"], Ids(second));
    }

    [Fact]
    public void RefreshKeepsTheLoadedListVisible()
    {
        TaskCompletionSource<EquatableList<Playlist>> second = new();
        int calls = 0;
        SidebarViewModel model = Loaded(Stub with { Playlists = _ => ++calls > 1 ? second.Task : Lists("VL1") });
        Load(model);
        Assert.Equal(2, calls);
        Assert.Equal(["VLLM", "VL1"], Ids(model));
    }

    [Fact]
    public void CreateInsertsUnderLikedMusicAndSurvivesALaggingList()
    {
        SidebarViewModel model = Loaded(Listing("VL1"));
        PlaylistCreation result = Result(model.CreateAsync(new NewPlaylistDraft("  Road trip  ")));
        Assert.Equal(new PlaylistCreation.Created("VLNEW"), result);
        Assert.Equal(["VLLM", "VLNEW", "VL1"], Ids(model));
        Assert.Equal("Road trip", Assert.IsType<SidebarState.Loaded>(model.State).Playlists[1].Title);
        Load(model);
        Assert.Equal(["VLLM", "VLNEW", "VL1"], Ids(model));
        Assert.True(model.OwnershipOf("VLNEW"));
    }

    [Fact]
    public void PendingInsertIsDroppedOnceTheServerListHasIt()
    {
        SidebarViewModel synced = Loaded(
            Stub with { Playlists = _ => Task.FromResult<EquatableList<Playlist>>([Playlist("VLNEW", "Server name")]) });
        _ = Result(synced.CreateAsync(new NewPlaylistDraft("A")));
        Load(synced);
        Assert.Equal(["VLLM", "VLNEW"], Ids(synced));
        Assert.Equal("Server name", Assert.IsType<SidebarState.Loaded>(synced.State).Playlists[1].Title);
    }

    [Theory]
    [InlineData(RemoteFailure.Transient)]
    [InlineData(RemoteFailure.UnreadableResponse)]
    public void AmbiguousErrorsOnCreateMeanItMayExistAndItIsNeverResent(RemoteFailure failure)
    {
        SidebarViewModel model = Loaded(Stub with
        {
            Create = _ =>
            {
                _calls.Add("create");
                throw Rejected(failure);
            },
        });
        Assert.IsType<PlaylistCreation.MayExist>(Result(model.CreateAsync(new NewPlaylistDraft("A"))));
        Assert.Equal(["create"], _calls);
        Assert.Equal(["VLLM"], Ids(model));
    }

    [Fact]
    public void OtherCreateErrorsFail()
    {
        SidebarViewModel model = Loaded(Stub with { Create = _ => throw EntityPages.Failure() });
        Assert.IsType<PlaylistCreation.Failed>(Result(model.CreateAsync(new NewPlaylistDraft("A"))));
    }

    [Fact]
    public void DeleteIsNotUndoneByALaggingList()
    {
        SidebarViewModel model = Loaded(Listing("VL1", "VL2"));
        Assert.True(Result(model.DeleteAsync("VL1")));
        Assert.Equal(["VLLM", "VL2"], Ids(model));
        Load(model);
        Assert.Equal(["VLLM", "VL2"], Ids(model));
    }

    [Fact]
    public void FailedDeleteAndRemoveRollBackWithAToast()
    {
        SidebarViewModel model = Loaded(Listing("VL1", "VL2") with
        {
            Delete = _ => throw EntityPages.Failure(),
            RemoveFromLibrary = _ => throw EntityPages.Failure(),
        });
        Assert.False(Result(model.DeleteAsync("VL1")));
        Assert.Equal(["VLLM", "VL1", "VL2"], Ids(model));
        Assert.Equal("Couldn't update your library", _toasts.Message);
        Assert.False(Result(model.RemoveFromLibraryAsync("VL2")));
        Assert.Equal(["VLLM", "VL1", "VL2"], Ids(model));
    }

    [Fact]
    public void RemoveFromLibrarySendsTheBrowseId()
    {
        SidebarViewModel model = Loaded(Listing("VL1") with
        {
            RemoveFromLibrary = id =>
            {
                _calls.Add(id);
                return Task.CompletedTask;
            },
        });
        Assert.True(Result(model.RemoveFromLibraryAsync("VL1")));
        Assert.Equal(["VL1"], _calls);
        Assert.Equal(["VLLM"], Ids(model));
    }

    [Fact]
    public void ApplyLibraryChangeInsertsAndRemoves()
    {
        SidebarViewModel model = Loaded(Listing("VL1"));
        model.ApplyLibraryChange(Playlist("VL9"), isSaved: true);
        Assert.Equal(["VLLM", "VL9", "VL1"], Ids(model));
        model.ApplyLibraryChange(Playlist("VL1"), isSaved: false);
        Assert.Equal(["VLLM", "VL9"], Ids(model));
        model.ApplyLibraryChange(Playlist("VL1"), isSaved: true);
        Assert.Equal(["VLLM", "VL9", "VL1"], Ids(model));
    }

    [Fact]
    public void ListsIsTrueOnlyForALoadedPlaylist()
    {
        SidebarViewModel model = Model(Listing("VL1"));
        Assert.False(model.Lists("VL1"));
        Load(model);
        Assert.True(model.Lists("VL1"));
        Assert.False(model.Lists("VL2"));
    }

    [Fact]
    public void OwnershipPrefixRulesAndCache()
    {
        SidebarViewModel model = Model(Stub with
        {
            IsOwned = id =>
            {
                _calls.Add(id);
                return Task.FromResult(id == "VLmine");
            },
        });
        Assert.Null(model.OwnershipOf(Route.LikedMusicBrowseId));
        Assert.False(model.OwnershipOf("VLRDCLAK1"));
        Assert.False(model.OwnershipOf("VLOLAK5uy_x"));
        Assert.False(model.OwnershipOf("VLRDEM1"));
        Assert.Null(model.OwnershipOf("VLmine"));
        foreach (string id in new[] { "VLmine", "VLmine", "VLsaved", "VLRDCLAK1", Route.LikedMusicBrowseId })
        {
            Assert.Null(Result(model.ResolveOwnershipAsync(id)));
        }

        Assert.True(model.OwnershipOf("VLmine"));
        Assert.False(model.OwnershipOf("VLsaved"));
        Assert.Equal(["VLmine", "VLsaved"], _calls);
    }

    [Fact]
    public void FailedOwnershipLookupStaysUnknown()
    {
        SidebarViewModel model = Model(Stub with { IsOwned = _ => throw EntityPages.Failure() });
        Assert.NotNull(Result(model.ResolveOwnershipAsync("VL1")));
        Assert.Null(model.OwnershipOf("VL1"));
    }

    [Fact]
    public void ResetDropsInFlightResultsAndTheCaches()
    {
        TaskCompletionSource<EquatableList<Playlist>> answer = new();
        SidebarViewModel model = Model(Stub with { Playlists = _ => answer.Task });
        _ = Result(model.CreateAsync(new NewPlaylistDraft("A")));
        Load(model);
        model.Reset();
        answer.SetResult([Playlist("VLold")]);
        _context.Drain();
        Assert.IsType<SidebarState.Loading>(model.State);
        Assert.Null(model.OwnershipOf("VLNEW"));
    }

    [Fact]
    public void LoadAfterResetEndsLoaded()
    {
        SidebarViewModel model = Model(Listing("VL1"));
        model.Reset();
        Load(model);
        Assert.Equal(["VLLM", "VL1"], Ids(model));
    }

    [Fact]
    public void MutationResultAfterResetIsDiscarded()
    {
        TaskCompletionSource<PlaylistId> answer = new();
        SidebarViewModel model = Loaded(Stub with { Create = _ => answer.Task });
        Task<PlaylistCreation> task = model.CreateAsync(new NewPlaylistDraft("A"));
        model.Reset();
        answer.SetResult(PlaylistId.Create("NEW"));
        Assert.IsType<PlaylistCreation.Discarded>(Result(task));
    }

    /// <summary>On an account change the toasts reset before the sidebar does; an add landing in between must stay silent.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AddFinishingAfterToastResetShowsNothing(bool fails)
    {
        TaskCompletionSource<IReadOnlyList<AddedPlaylistRow>> answer = new();
        SidebarViewModel model = Loaded(Mix() with { Edit = (_, _) => answer.Task });
        Add(model);
        _toasts.Reset();
        if (fails)
        {
            answer.SetException(EntityPages.Failure());
        }
        else
        {
            answer.SetResult([new AddedPlaylistRow(VideoId.Create("a"), "s1")]);
        }

        _context.Drain();
        Assert.Null(_toasts.Toast);
        Assert.False(_toasts.UndoHistory.CanUndo);
    }

    [Fact]
    public void AddSendsOneBatchedEditAndUndoRemovesTheAddedRows()
    {
        SidebarViewModel model = Loaded(Recording());
        Add(model, "VL1", "a", "b");
        Assert.Single(_calls);
        Assert.Equal("Added to Mix", _toasts.Message);
        Assert.True(model.OwnershipOf("VL1"));
        _toasts.Undo();
        _context.Drain();
        Assert.Contains("Remove", _calls[^1], StringComparison.Ordinal);
    }

    [Fact]
    public void RedoAddsAgainAndUndoAfterItRemovesTheNewRows()
    {
        SidebarViewModel model = Loaded(Recording());
        Add(model);
        Assert.Equal("Add to Playlist", _toasts.UndoHistory.UndoActionName);
        Undo();
        Assert.Equal(2, _calls.Count);
        Assert.Contains("Remove", _calls[1], StringComparison.Ordinal);
        Redo();
        Assert.Equal(3, _calls.Count);
        Assert.Contains("Add", _calls[2], StringComparison.Ordinal);
        Undo();
        Assert.Equal(4, _calls.Count);
        Assert.Contains("SetVideoId = s3", _calls[3], StringComparison.Ordinal);
    }

    [Fact]
    public void UndoAfterAnIdentityChangeSendsNothing()
    {
        SidebarViewModel model = Loaded(Recording());
        Add(model);
        model.Reset();
        _toasts.Undo();
        _context.Drain();
        Assert.Single(_calls);
    }

    [Theory]
    [InlineData(ResetKind.None, 3)]
    [InlineData(ResetKind.Sidebar, 2)]
    [InlineData(ResetKind.ToastsOnly, 2)]
    public void RedoQueuedBehindAnInFlightUndoIsSentOnlyIfTheIdentityIsUnchanged(ResetKind reset, int sent)
    {
        TaskCompletionSource<IReadOnlyList<AddedPlaylistRow>> removal = new();
        SidebarViewModel model = Loaded(Mix() with
        {
            Edit = (_, edits) =>
            {
                _calls.Add(edits[0].ToString());
                return edits[0] is PlaylistEdit.Remove ? removal.Task : EntityPages.AddedRows(edits);
            },
        });
        Add(model);
        Undo();
        Redo();
        if (reset == ResetKind.Sidebar)
        {
            model.Reset();
        }
        else if (reset == ResetKind.ToastsOnly)
        {
            _toasts.Reset();
        }

        removal.SetResult([]);
        _context.Drain();
        Assert.Equal(sent, _calls.Count);
    }

    [Fact]
    public void AddingNothingNewReportsAlreadyThere()
    {
        Add(Loaded(Mix()));
        Assert.Equal("Already in Mix", _toasts.Message);
        Assert.False(_toasts.Toast?.HasUndo);
    }

    [Fact]
    public void FailedAddShowsAnErrorWithoutUndo()
    {
        SidebarViewModel model = Model(Stub with { Edit = (_, _) => throw EntityPages.Failure() });
        Add(model);
        Assert.Equal("Couldn't add to the playlist", _toasts.Message);
        Assert.False(_toasts.Toast?.HasUndo);
        Assert.Null(model.OwnershipOf("VL1"));
    }

    [Theory]
    [MemberData(nameof(Rejections))]
    public void ARejectedChangeSpeaksOnlyWhenTheSessionSurvived(RejectedAction action, RemoteFailure failure)
    {
        int failing = action switch { RejectedAction.RedoAdd => 3, RejectedAction.UndoAdd => 2, _ => 1 };
        int edits = 0;
        SidebarViewModel model = Loaded(Listing("VLPL1") with
        {
            Delete = _ => throw Rejected(failure),
            RemoveFromLibrary = _ => throw Rejected(failure),
            Edit = (_, batch) => ++edits == failing ? throw Rejected(failure) : EntityPages.AddedRows(batch),
        });
        switch (action)
        {
            case RejectedAction.Delete:
                Assert.False(Result(model.DeleteAsync("VLPL1")));
                break;
            case RejectedAction.RemoveFromLibrary:
                Assert.False(Result(model.RemoveFromLibraryAsync("VLPL1")));
                break;
            default:
                Add(model, "VLPL1");
                if (action != RejectedAction.Add)
                {
                    Undo();
                }

                if (action == RejectedAction.RedoAdd)
                {
                    Redo();
                }

                Assert.Equal(failing, edits);
                break;
        }

        string message = action switch
        {
            RejectedAction.Add => "Couldn't add to T",
            RejectedAction.UndoAdd => "Couldn't undo",
            RejectedAction.RedoAdd => "Couldn't redo",
            _ => "Couldn't update your library",
        };
        Assert.Contains("VLPL1", Ids(model));
        Assert.Equal(failure == RemoteFailure.SessionEnded ? null : message, _toasts.Message);
    }

    [Theory]
    [InlineData(RemoteFailure.SessionEnded, typeof(PlaylistCreation.Discarded))]
    [InlineData(RemoteFailure.Unauthorized, typeof(PlaylistCreation.Failed))]
    [InlineData(RemoteFailure.RateLimited, typeof(PlaylistCreation.Failed))]
    public void ARefusedCreateIsNeverReportedAsPossiblyDone(RemoteFailure failure, Type result) => Assert.IsType(
        result, Result(Model(Stub with { Create = _ => throw Rejected(failure) }).CreateAsync(new NewPlaylistDraft())));

    [Theory]
    [InlineData(RemoteFailure.SessionEnded)]
    [InlineData(RemoteFailure.Unauthorized)]
    public void AFailedOwnershipLookupHandsBackItsError(RemoteFailure failure)
    {
        SidebarViewModel model = Model(Stub with { IsOwned = _ => throw Rejected(failure) });
        Assert.Equal(failure, Result(model.ResolveOwnershipAsync("VLPL1"))?.GetRemoteFailure());
        Assert.Null(model.OwnershipOf("VLPL1"));
    }

    [Fact]
    public void ALookupForTheOldAccountDoesNotReportItsFailure()
    {
        TaskCompletionSource<bool> answer = new();
        SidebarViewModel model = Model(Stub with { IsOwned = _ => answer.Task });
        Task<Exception?> lookup = model.ResolveOwnershipAsync("VLPL1");
        model.Reset();
        answer.SetException(EntityPages.Failure());
        Assert.IsType<OperationCanceledException>(Result(lookup));
    }

    /// <summary>On an account change the toasts reset before the sidebar does. A change that ends in between belongs to the old account.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ChangesFinishingAfterToastResetAreDiscarded(bool fails)
    {
        Task Answer()
        {
            _toasts.Reset();
            return fails ? throw EntityPages.Failure() : Task.CompletedTask;
        }

        SidebarViewModel model = Loaded(Answering(Answer));
        Assert.IsType<PlaylistCreation.Discarded>(Result(model.CreateAsync(new NewPlaylistDraft())));
        Assert.IsType<OperationCanceledException>(Result(model.ResolveOwnershipAsync("VLPL1")));
        Assert.Null(model.OwnershipOf("VLPL1"));
        Assert.False(Result(model.DeleteAsync("VLPL1")));
        Assert.Null(_toasts.Message);
    }

    private static SidebarLoader Answering(Func<Task> answer) => Listing("VLPL1") with
    {
        Create = async _ =>
        {
            await answer();
            return PlaylistId.Create("NEW");
        },
        Delete = async _ => await answer(),
        IsOwned = async _ =>
        {
            await answer();
            return false;
        },
    };

    /// <summary>A sign-out that fails resets the toasts but keeps the account, so its error must still show.</summary>
    [Fact]
    public void ARejectedChangeAfterAFailedSignOutStillReports()
    {
        SidebarViewModel model = Loaded(Answering(() =>
        {
            _toasts.Reset();
            throw Rejected(RemoteFailure.Unauthorized);
        }));
        Assert.IsType<PlaylistCreation.Failed>(Result(model.CreateAsync(new NewPlaylistDraft())));
        Assert.Equal(RemoteFailure.Unauthorized, Result(model.ResolveOwnershipAsync("VLPL1"))?.GetRemoteFailure());
        Assert.False(Result(model.DeleteAsync("VLPL1")));
        Assert.Contains("VLPL1", Ids(model));
        Assert.NotNull(_toasts.Message);
    }

    /// <summary>A click while the hover lookup is in flight must learn how that lookup ended, or it shows the generic toast.</summary>
    [Fact]
    public void ALookupThatJoinsOneInFlightLearnsThatTheSessionEnded()
    {
        TaskCompletionSource<bool> answer = new();
        SidebarViewModel model = Model(Stub with
        {
            IsOwned = _ =>
            {
                _calls.Add("asked");
                return answer.Task;
            },
        });
        _ = model.ResolveOwnershipAsync("VLPL1");
        Task<Exception?> click = model.ResolveOwnershipAsync("VLPL1");
        answer.SetException(Rejected(RemoteFailure.SessionEnded));
        Assert.Equal(RemoteFailure.SessionEnded, Result(click)?.GetRemoteFailure());
        Assert.Single(_calls);
    }

    [Fact]
    public void AGuestChangesNothing()
    {
        SidebarViewModel model = Model(Stub, signedIn: false);
        Assert.IsType<PlaylistCreation.Failed>(Result(model.CreateAsync(new NewPlaylistDraft("A"))));
        Assert.False(Result(model.DeleteAsync("VL1")));
        Assert.Null(Result(model.ResolveOwnershipAsync("VL1")));
        Assert.Null(model.OwnershipOf("VL1"));
    }

    /// <summary>The question before a removal from the keyboard, in the macOS <c>SidebarView</c>.</summary>
    [Theory]
    [InlineData("VLmine", true)]
    [InlineData("VLsaved", false)]
    public void ARemovalAsksWhatTheOwnerAllows(string browseId, bool deletes)
    {
        SidebarViewModel model = Model(Stub with { IsOwned = id => Task.FromResult(id == "VLmine") });
        Assert.Equal(deletes, Result(model.ResolveRemovalAsync(browseId)));
        Assert.Null(_toasts.Message);
    }

    [Fact]
    public void ARemovalWithAnUnknownOwnerShowsTheError()
    {
        Assert.Null(Result(Model(Stub with { IsOwned = _ => throw EntityPages.Failure() }).ResolveRemovalAsync("VL1")));
        Assert.Equal("Couldn't update your library", _toasts.Message);
    }

    [Fact]
    public void ARemovalOfTheOldAccountIsSilent()
    {
        TaskCompletionSource<bool> answer = new();
        SidebarViewModel model = Model(Stub with { IsOwned = _ => answer.Task });
        Task<bool?> removal = model.ResolveRemovalAsync("VL1");
        model.Reset();
        answer.SetException(EntityPages.Failure());
        Assert.Null(Result(removal));
        Assert.Null(_toasts.Message);
    }

    /// <summary>The add-to-playlist flyout: a playlist whose owner is not known yet is offered too, the server refuses it if need be.</summary>
    [Fact]
    public void SongsCanGoToEveryPlaylistNotKnownToBeSomeoneElses()
    {
        SidebarViewModel model = Loaded(Stub with
        {
            Playlists = _ => Task.FromResult<EquatableList<Playlist>>(
                [Playlist(Route.LikedMusicBrowseId, "Liked"), Playlist("VL1", "Road mix"), Playlist("VL2", "Theirs"), Playlist("VL3", "Chill")]),
            IsOwned = browseId => Task.FromResult(browseId != "VL2"),
        });
        Assert.Equal(["VL1", "VL2", "VL3"], model.PlaylistsToAddTo("").Select(playlist => playlist.BrowseId));
        _ = Result(model.ResolveOwnershipAsync("VL2"));
        Assert.Equal(["VL1", "VL3"], model.PlaylistsToAddTo("  ").Select(playlist => playlist.BrowseId));
        Assert.Equal(["VL1"], model.PlaylistsToAddTo(" MIX ").Select(playlist => playlist.BrowseId));
    }

    [Fact]
    public void NoPlaylistIsOfferedBeforeTheListIsLoaded() => Assert.Empty(Model(Listing("VL1")).PlaylistsToAddTo(""));

    [Fact]
    public void ADropTakesTheSongsExceptOnAPlaylistKnownToBeSomeoneElses()
    {
        SidebarViewModel model = Loaded(Stub with
        {
            Playlists = _ => Lists(Route.LikedMusicBrowseId, "VL1", "VL2"),
            IsOwned = browseId => Task.FromResult(browseId == "VL1"),
        });
        TrackDrag songs = new(["a", "b"]);
        Assert.Equal(Songs("a", "b"), model.SongsToDrop(songs, "VL2"));
        _ = Result(model.ResolveOwnershipAsync("VL2"));
        Assert.Empty(model.SongsToDrop(songs, "VL2"));
        Assert.Equal(Songs("a", "b"), model.SongsToDrop(songs, "VL1"));
        Assert.Equal(Songs("a", "b"), model.SongsToDrop(songs, Route.LikedMusicBrowseId));
        Assert.Empty(model.SongsToDrop(new TrackDrag(PlaylistId: "OLAK1"), "VL1"));
    }
}
