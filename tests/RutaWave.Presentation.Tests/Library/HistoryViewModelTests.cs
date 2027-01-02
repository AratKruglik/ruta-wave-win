using RutaWave.Music.Catalog;
using RutaWave.Music.Library;
using RutaWave.Music.SharedKernel;
using RutaWave.Music.Tests.Library;
using RutaWave.Presentation.Components;
using RutaWave.Presentation.Library;
using RutaWave.Presentation.Shell;
using RutaWave.Presentation.Tests.Entity;
using RutaWave.Presentation.Tests.Search;
using RutaWave.Presentation.Theme;
using Xunit;

namespace RutaWave.Presentation.Tests.Library;

/// <summary>
/// Port of the macOS <c>HistoryModelTests</c>; the toast closes when the clock is moved. The two cases about selection keys
/// come with the track selection in row 4.11.
/// </summary>
public sealed class HistoryViewModelTests : IDisposable
{
    private static readonly HistoryDay TwoRows = new("Today", [Entry("a"), Entry("b")]);

    private readonly SingleThreadedContext _context = SingleThreadedContext.Install();
    private readonly ManualTimeProvider _time = new();
    private readonly ToastCenter _toasts;
    private readonly List<string> _sent = [];
    private readonly List<string?> _pageIds = [];
    private int _loads;

    public HistoryViewModelTests() => _toasts = new ToastCenter(_time);

    public void Dispose() => _context.Dispose();

    private static HistoryEntry Entry(string id, string? token = "tok") =>
        new(new Track(VideoId.Create(id), id), token is null ? null : $"{token}-{id}");

    private static Task<EquatableList<HistoryDay>> Days(params HistoryDay[] days) =>
        Task.FromResult<EquatableList<HistoryDay>>([.. days]);

    private static LibraryLoader Loader(Func<Task<EquatableList<HistoryDay>>> history, Func<Task>? feedback = null) =>
        LibraryTestLoader.Stub with { History = _ => history(), Feedback = (_, _) => (feedback ?? (() => Task.CompletedTask))() };

    /// <summary>Counts the loads.</summary>
    private LibraryLoader Counting(Func<int, Task<EquatableList<HistoryDay>>> history, Func<Task>? feedback = null) =>
        Loader(() => history(++_loads), feedback);

    private HistoryViewModel Model(LibraryLoader loader, string? pageId = null) => new(loader, _toasts, EntityPages.Strings, pageId);

    private void Load(HistoryViewModel model)
    {
        _ = model.LoadAsync(cancellationToken: TestContext.Current.CancellationToken);
        _context.Drain();
    }

    private HistoryViewModel Loaded(LibraryLoader loader, string? pageId = null)
    {
        HistoryViewModel model = Model(loader, pageId);
        Load(model);
        return model;
    }

    /// <summary>Today: a, b and c without a token. Yesterday: d.</summary>
    private HistoryViewModel Loaded(Func<IReadOnlyList<string>, Task>? feedback = null, string? pageId = null) => Loaded(
        LibraryTestLoader.Stub with
        {
            History = _ => Days(
                new HistoryDay("Today", [Entry("a"), Entry("b"), Entry("c", token: null)]),
                new HistoryDay("Yesterday", [Entry("d")]),
                new HistoryDay("Empty", [])),
            Feedback = (tokens, sentPageId) =>
            {
                _sent.Add(string.Join(' ', tokens));
                _pageIds.Add(sentPageId);
                return feedback?.Invoke(tokens) ?? Task.CompletedTask;
            },
        },
        pageId);

    private void CloseToast()
    {
        _time.Advance(TimeSpan.FromSeconds(MotionTokens.ToastActionSeconds));
        _context.Drain();
    }

    private static string Rows(HistoryViewModel model) => model.State is HistoryState.Loaded { Days: var days }
        ? string.Join(" | ", days.Select(day => string.Join(' ', day.Entries.Select(entry => entry.Song.VideoId.RawValue))))
        : "";

    private static RemoteFailureException Rejected(RemoteFailure failure) => new RemoteFailureException(failure);

    [Fact]
    public void ReconnectReloadsAFailedHistory()
    {
        HistoryViewModel model = Loaded(Loader(() => throw EntityPages.Failure()));
        Assert.IsType<HistoryState.Failed>(model.State);
        int before = model.LoadKey;
        model.ReloadIfFailed();
        Assert.NotEqual(before, model.LoadKey);
    }

    [Fact]
    public void ARevisitRefreshesUnlessARemovalIsPending()
    {
        HistoryViewModel model = Loaded(Counting(_ => Days(TwoRows)));
        Load(model);
        Assert.Equal(2, _loads);
        model.Remove([Entry("a")]);
        Load(model);
        Assert.Equal(2, _loads);
        CloseToast();
        Assert.Null(_toasts.Toast);
        Load(model);
        Assert.Equal(3, _loads);
    }

    [Fact]
    public void DaysWithoutEntriesAreDropped() =>
        Assert.Equal(["Today", "Yesterday"], Assert.IsType<HistoryState.Loaded>(Loaded().State).Days.Select(day => day.Title));

    [Fact]
    public void NoDaysIsEmptyAndAFailureCanBeRetried()
    {
        Assert.IsType<HistoryState.Empty>(Loaded(Loader(() => Days())).State);
        HistoryViewModel retried = Loaded(Counting(count => count == 1 ? throw EntityPages.Failure() : Days(TwoRows)));
        Assert.IsType<HistoryState.Failed>(retried.State);
        retried.Retry();
        Load(retried);
        Assert.Equal("a b", Rows(retried));
    }

    [Fact]
    public void RemovalHidesRowsAtOnceAndSendsOneRequestWhenTheToastCloses()
    {
        HistoryViewModel model = Loaded();
        model.Remove([Entry("a"), Entry("d")]);
        Assert.Equal("b c", Rows(model));
        Assert.Equal("Removed 2 from history", _toasts.Message);
        _context.Drain();
        Assert.Empty(_sent);
        CloseToast();
        Assert.Equal(["tok-a tok-d"], _sent);
    }

    [Fact]
    public void UndoRestoresRowsAcrossDaysAndSendsNothing()
    {
        HistoryViewModel model = Loaded();
        model.Remove([Entry("a"), Entry("d")]);
        _toasts.Undo();
        Assert.Equal("a b c | d", Rows(model));
        CloseToast();
        Assert.Empty(_sent);
    }

    [Fact]
    public void AMixedSelectionSkipsRowsWithoutATokenAndCountsTheRest()
    {
        HistoryViewModel model = Loaded();
        model.Remove([Entry("a"), Entry("c", token: null)]);
        Assert.Equal("Removed from history", _toasts.Message);
        Assert.Equal("b c | d", Rows(model));
    }

    [Fact]
    public void ASelectionWithoutTokensShowsNoToastAndSendsNothing()
    {
        HistoryViewModel model = Loaded();
        model.Remove([Entry("c", token: null)]);
        Assert.Null(_toasts.Toast);
        Assert.Equal("a b c | d", Rows(model));
        Assert.Empty(_sent);
    }

    [Fact]
    public void ASecondRemovalSendsTheFirstAtOnce()
    {
        HistoryViewModel model = Loaded();
        model.Remove([Entry("a")]);
        model.Remove([Entry("b")]);
        _context.Drain();
        Assert.Equal(["tok-a"], _sent);
        CloseToast();
        Assert.Equal(["tok-a", "tok-b"], _sent);
    }

    [Fact]
    public void AFailureBringsEveryRowOfItsBatchBackWithOneToast()
    {
        HistoryViewModel model = Loaded(_ => throw EntityPages.Failure());
        model.Remove([Entry("b"), Entry("d")]);
        CloseToast();
        Assert.Equal("a b c | d", Rows(model));
        Assert.Equal("Couldn't remove from history", _toasts.Message);
    }

    [Theory]
    [InlineData(RemoteFailure.SessionEnded, null)]
    [InlineData(RemoteFailure.Unauthorized, "Couldn't remove from history")]
    public void ARejectedRemovalRestoresTheRows(RemoteFailure failure, string? message)
    {
        HistoryViewModel model = Loaded(_ => throw Rejected(failure));
        model.Remove([Entry("b"), Entry("d")]);
        CloseToast();
        Assert.Equal("a b c | d", Rows(model));
        Assert.Equal(message, _toasts.Message);
    }

    [Fact]
    public void AFailureToastSendsANewerPendingBatchAndKeepsItsRowsHidden()
    {
        TaskCompletionSource first = new();
        HistoryViewModel model = Loaded(tokens => tokens[0] == "tok-a" ? first.Task : Task.CompletedTask);
        model.Remove([Entry("a")]);
        model.Remove([Entry("b")]);
        first.SetException(EntityPages.Failure());
        _context.Drain();
        Assert.Equal(["tok-a", "tok-b"], _sent);
        Assert.Equal("a c | d", Rows(model));
        Assert.Equal("Couldn't remove from history", _toasts.Message);
    }

    [Fact]
    public void AReloadWhilePendingKeepsTheRowsHidden()
    {
        HistoryViewModel model = Loaded();
        model.Remove([Entry("a")]);
        model.Retry();
        Load(model);
        Assert.Equal("b c | d", Rows(model));
    }

    [Fact]
    public void RemovingEverythingShowsTheEmptyStateAndUndoRestoresTheDay()
    {
        HistoryViewModel model = Loaded(Loader(() => Days(new HistoryDay("Today", [Entry("a")]))));
        model.Remove([Entry("a")]);
        Assert.IsType<HistoryState.Empty>(model.State);
        _toasts.Undo();
        Assert.Equal("a", Rows(model));
    }

    [Fact]
    public void ASentRowIsNotSentTwice()
    {
        HistoryViewModel model = Loaded();
        model.Remove([Entry("a")]);
        CloseToast();
        model.Remove([Entry("a")]);
        _context.Drain();
        Assert.Single(_sent);
        Assert.Null(_toasts.Toast);
    }

    [Fact]
    public void AnIdentityChangeWhileARemovalIsPendingSendsNothing()
    {
        HistoryViewModel model = Loaded();
        model.Remove([Entry("a")]);
        model.CancelInFlight();
        CloseToast();
        Assert.Empty(_sent);
        model.Remove([Entry("b")]);
        Assert.Null(_toasts.Toast);
    }

    [Fact]
    public void AnIdentityChangeWhileAFailureIsPendingAppliesNothing()
    {
        TaskCompletionSource answer = new();
        HistoryViewModel model = Loaded(_ => answer.Task);
        model.Remove([Entry("a")]);
        CloseToast();
        model.CancelInFlight();
        answer.SetException(EntityPages.Failure());
        _context.Drain();
        Assert.Null(_toasts.Message);
    }

    [Fact]
    public void TheRequestCarriesTheChannelTheModelWasMadeFor()
    {
        HistoryViewModel model = Loaded(pageId: "123");
        model.Remove([Entry("a")]);
        CloseToast();
        Assert.Equal(["123"], _pageIds);
    }

    [Fact]
    public void ARequestRefusedForAnotherChannelKeepsTheRowsHiddenWithoutAToast()
    {
        HistoryViewModel model = Loaded(_ => throw Rejected(RemoteFailure.IdentityChanged));
        model.Remove([Entry("a")]);
        CloseToast();
        Assert.Single(_sent);
        Assert.Null(_toasts.Toast);
        Assert.Equal("b c | d", Rows(model));
    }

    [Fact]
    public void ControlZUndoesAPendingRemovalButNotASentOne()
    {
        HistoryViewModel model = Loaded();
        model.Remove([Entry("a")]);
        _toasts.UndoHistory.Undo();
        Assert.Equal("a b c | d", Rows(model));
        model.Remove([Entry("b")]);
        CloseToast();
        Assert.Equal(["tok-b"], _sent);
        Assert.False(_toasts.UndoHistory.CanUndo);
    }

    [Fact]
    public void ARetiredModelDoesNotLoad()
    {
        HistoryViewModel model = Model(Loader(() => Days(TwoRows)));
        model.CancelInFlight();
        Load(model);
        Assert.IsType<HistoryState.Loading>(model.State);
    }

    [Fact]
    public void ARevisitWhileTheServerHasNotAnsweredADeletionDoesNotReload()
    {
        TaskCompletionSource server = new();
        HistoryViewModel model = Loaded(Counting(_ => Days(TwoRows), () => server.Task));
        model.Remove([Entry("a")]);
        CloseToast();
        Load(model);
        Assert.Equal(1, _loads);
        Assert.Equal("b", Rows(model));
        server.SetResult();
        _context.Drain();
        Load(model);
        Assert.Equal(2, _loads);
    }

    [Fact]
    public void ARefreshStartedBeforeARemovalCannotBringTheRowBack()
    {
        TaskCompletionSource<EquatableList<HistoryDay>> response = new();
        HistoryViewModel model = Loaded(Counting(count => count == 1 ? Days(TwoRows) : response.Task));
        Load(model);
        model.Remove([Entry("a")]);
        response.SetResult([new HistoryDay("Today", [Entry("a", "new"), Entry("b", "new")])]);
        _context.Drain();
        Assert.Equal("b", Rows(model));
    }

    [Fact]
    public void AFailedRefreshKeepsTheRowsAndReconnectReloads()
    {
        HistoryViewModel model = Loaded(Counting(count => count == 2 ? throw EntityPages.Failure() : Days(TwoRows)));
        Load(model);
        Assert.Equal("a b", Rows(model));
        int before = model.LoadKey;
        model.ReloadIfFailed();
        Assert.NotEqual(before, model.LoadKey);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnUndoneOrRefusedRemovalDoesNotBlockLaterRefreshes(bool isUndone)
    {
        HistoryViewModel model = Loaded(Counting(_ => Days(TwoRows), () => throw EntityPages.Failure()));
        model.Remove([Entry("a")]);
        if (isUndone)
        {
            _toasts.Undo();
        }
        else
        {
            CloseToast();
        }

        Assert.Equal("a b", Rows(model));
        Load(model);
        Assert.Equal(2, _loads);
    }

    /// <summary>The reload after a reconnect skips the pending guard, and its rows may carry new tokens.</summary>
    [Fact]
    public void AReconnectReloadWhileARemovalIsPendingKeepsTheRowHidden()
    {
        HistoryViewModel model = Loaded(Counting(count => count == 2
            ? throw EntityPages.Failure()
            : Days(new HistoryDay("Today", [Entry("a", $"v{count}"), Entry("b", $"v{count}")]))));
        Load(model);
        model.Remove([Entry("a", "v1")]);
        model.ReloadIfFailed();
        Load(model);
        Assert.Equal("b", Rows(model));
    }

    [Fact]
    public void ARemovalDroppedByAToastResetShowsTheRowAndLetsHistoryRefresh()
    {
        HistoryViewModel model = Loaded(Counting(_ => Days(TwoRows)));
        model.Remove([Entry("a")]);
        _toasts.Reset();
        Load(model);
        Assert.Equal(2, _loads);
        Assert.Equal("a b", Rows(model));
    }

    [Fact]
    public void AToastResetDoesNotReleaseARemovalAlreadyBeingSent()
    {
        TaskCompletionSource response = new();
        HistoryViewModel model = Loaded(Counting(_ => Days(TwoRows), () => response.Task));
        model.Remove([Entry("a")]);
        CloseToast();
        _toasts.Reset();
        Load(model);
        Assert.Equal(1, _loads);
        Assert.Equal("b", Rows(model));
    }

    [Fact]
    public void AResponseThatArrivesAfterAnAccountSwitchIsIgnored()
    {
        TaskCompletionSource<EquatableList<HistoryDay>> response = new();
        HistoryViewModel model = Loaded(Loader(() => response.Task));
        model.CancelInFlight();
        response.SetResult([TwoRows]);
        _context.Drain();
        Assert.Equal("", Rows(model));
    }

    /// <summary>The page follows this property alone.</summary>
    [Fact]
    public void EveryChangeOfTheRowsIsAnnounced()
    {
        HistoryViewModel model = Loaded();
        int changes = 0;
        model.PropertyChanged += (_, e) => changes += e.PropertyName == nameof(HistoryViewModel.State) ? 1 : 0;
        model.Remove([Entry("a")]);
        Assert.Equal(1, changes);
        _toasts.Undo();
        Assert.Equal(2, changes);
    }

    [Fact]
    public void ARefreshNeverMovesTheSelectionToAnotherPlayOfTheSameSong()
    {
        HistoryEntry old = Entry("a", token: "yesterday");
        TrackSelection selection = new();
        selection.SelectOnly(HistoryEntries.SelectionKeys([old])[0]);

        HistoryEntry[] kept = [Entry("a", token: "today"), old];
        IReadOnlyList<string> keys = HistoryEntries.SelectionKeys(kept);
        selection.Retain(keys);
        Assert.Equal([old], kept.Where((_, i) => selection.Contains(keys[i])));

        selection.Retain(HistoryEntries.SelectionKeys([Entry("a", token: "new1"), Entry("a", token: "new2")]));
        Assert.True(selection.IsEmpty);
    }

    [Fact]
    public void RepeatedRowsWithoutATokenKeepUniqueKeys() =>
        Assert.Equal(["a", "a#2"], HistoryEntries.SelectionKeys([Entry("a", token: null), Entry("a", token: null)]));
}
