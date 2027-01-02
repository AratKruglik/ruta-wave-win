using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;
using RutaWave.Music.Tests.Library;
using RutaWave.Presentation.Localization;
using RutaWave.Presentation.Navigation;
using RutaWave.Presentation.Search;
using RutaWave.Presentation.Shell;
using RutaWave.Presentation.Tests.Localization;
using Xunit;

namespace RutaWave.Presentation.Tests.Search;

/// <summary>Port of the macOS <c>SearchFieldModelTests</c>; answers wait on task sources where those tests sleep.</summary>
public sealed class SearchFieldViewModelTests : IDisposable
{
    private static readonly DictionaryStrings Strings = DictionaryStrings.FromResw("en-US");

    private readonly SingleThreadedContext _context = SingleThreadedContext.Install();
    private readonly ToastCenter _toasts = new();
    private readonly List<string> _inputs = [];
    private readonly List<(string Token, string? PageId)> _feedback = [];
    private readonly List<TimeSpan> _delays = [];
    private Func<TimeSpan, CancellationToken, Task> _delay = (_, _) => Task.CompletedTask;

    public void Dispose() => _context.Dispose();

    private static InvalidOperationException Failure() => new();

    private static SearchHistoryEntry Entry(string query) => new(query, $"t-{query}");

    private static SearchFieldRow.History HistoryRow(string query) => new(Entry(query));

    private static Task<SearchSuggestions> Rich(string[]? history = null, string[]? queries = null, MusicItem[]? items = null) =>
        Task.FromResult(new SearchSuggestions([.. queries ?? []], [.. items ?? []], [.. (history ?? []).Select(Entry)]));

    private SearchFieldViewModel Make(
        Func<string, Task<SearchSuggestions>>? suggestions = null, Func<string, Task>? feedback = null, bool isSignedIn = true) => new(
        new SearchLoader(
            (input, _) =>
            {
                _inputs.Add(input);
                return suggestions is null ? Rich() : suggestions(input);
            },
            (_, _, _) => throw Failure(),
            (_, _) => throw Failure(),
            (token, pageId) =>
            {
                _feedback.Add((token, pageId));
                return feedback is null ? Task.CompletedTask : feedback(token);
            },
            (_, _) => Task.CompletedTask),
        () => isSignedIn,
        () => "page",
        _toasts,
        Strings,
        (time, token) =>
        {
            _delays.Add(time);
            return _delay(time, token);
        });

    private void Suggest(SearchFieldViewModel model)
    {
        Task suggest = model.SuggestAsync(TestContext.Current.CancellationToken);
        _context.Drain();
        Assert.True(suggest.IsCompletedSuccessfully);
    }

    [Fact]
    public void ASupersededKeystrokeNeverRequestsOrShows()
    {
        TaskCompletionSource<SearchSuggestions> late = new();
        SearchFieldViewModel model = Make(input => input == "ra" ? late.Task : Rich(queries: [input]));
        using CancellationTokenSource first = new();
        model.Edit("ra");
        Task superseded = model.SuggestAsync(first.Token);
        model.Edit("rad");
        first.Cancel();
        Suggest(model);
        late.SetResult(new SearchSuggestions(["ra"]));
        _context.Drain();
        Assert.True(superseded.IsCompletedSuccessfully);
        Assert.Equal([new SearchFieldRow.Query("rad")], model.Rows);
        Assert.Equal("rad", _inputs[^1]);
    }

    [Fact]
    public void AGuestWithEmptyTextSendsNothingAndShowsNoDropdown()
    {
        SearchFieldViewModel model = Make(_ => Rich(["x"]), isSignedIn: false);
        model.Open();
        Suggest(model);
        Assert.Empty(_inputs);
        Assert.Empty(model.Rows);
        Assert.False(model.IsDropdownVisible);
    }

    [Fact]
    public void SignedInEmptyTextShowsAtMostSevenHistoryRowsFirst()
    {
        SearchFieldViewModel model = Make(_ => Rich([.. Enumerable.Range(1, 9).Select(i => $"h{i}")], ["q"]));
        model.Open();
        Suggest(model);
        Assert.Equal(SearchFieldViewModel.HistoryLimit + 1, model.Rows.Count);
        Assert.Equal(HistoryRow("h1"), model.Rows[0]);
        Assert.Equal(new SearchFieldRow.Query("q"), model.Rows[^1]);
    }

    [Fact]
    public void SuggestionErrorsAndEmptyResponsesCloseSilently()
    {
        SearchFieldViewModel failing = Make(_ => throw Failure());
        failing.Edit("a");
        Suggest(failing);
        Assert.False(failing.IsDropdownVisible);
        SearchFieldViewModel empty = Make();
        empty.Edit("a");
        Suggest(empty);
        Assert.False(empty.IsDropdownVisible);
        Assert.Null(_toasts.Message);
    }

    [Fact]
    public void HighlightWalksHistoryThenQueriesThenItemsAndWraps()
    {
        SearchFieldViewModel model = Make(_ => Rich(["h"], ["q"], [new MusicItem.ArtistItem(new Artist("UC1", "A"))]));
        model.Edit("a");
        Suggest(model);
        model.MoveHighlight(1);
        Assert.Equal(0, model.Highlighted);
        model.MoveHighlight(1);
        model.MoveHighlight(1);
        Assert.Equal(2, model.Highlighted);
        model.MoveHighlight(1);
        Assert.Equal(0, model.Highlighted);
        model.MoveHighlight(-1);
        Assert.Equal(2, model.Highlighted);
    }

    [Fact]
    public void SubmitRunsTheHighlightOrTheTrimmedQuery()
    {
        SearchFieldViewModel model = Make(_ => Rich(queries: ["radiohead"]));
        model.Edit("  rad ");
        Suggest(model);
        model.MoveHighlight(1);
        Assert.Equal(new SearchFieldAction.Search("radiohead"), model.Submit());
        model.Edit("radiohead");
        Assert.False(model.IsOpen);
        model.Edit("  rad ");
        Assert.Equal(new SearchFieldAction.Search("rad"), model.Submit());
        model.Edit("   ");
        Assert.Null(model.Submit());
    }

    [Fact]
    public void EntityRowsMapToOpenRadioOrPlay()
    {
        SearchFieldViewModel model = Make();
        MusicItem artist = new MusicItem.ArtistItem(new Artist("UC1", "A"));
        MusicItem album = new MusicItem.AlbumItem(new Album("MPREb1", "B"));
        Track song = new(VideoId.Create("v"), "S");
        MusicItem mix = new MusicItem.PlaylistItem(new Playlist("RDCLAK1", "Mix"));
        Assert.Equal(new SearchFieldAction.Open(new Route.Artist("UC1")), model.Activate(new SearchFieldRow.Item(artist)));
        Assert.Equal(new SearchFieldAction.Open(new Route.Album("MPREb1")), model.Activate(new SearchFieldRow.Item(album)));
        Assert.Equal(new SearchFieldAction.Radio(song), model.Activate(new SearchFieldRow.Item(new MusicItem.TrackItem(song))));
        Assert.Equal(new SearchFieldAction.Play(mix), model.Activate(new SearchFieldRow.Item(mix)));
    }

    [Fact]
    public void EscapeClosesThenClearsThenGivesUp()
    {
        SearchFieldViewModel model = Make(_ => Rich(queries: ["q"]));
        model.Edit("abc");
        Suggest(model);
        Assert.True(model.Escape());
        Assert.False(model.IsDropdownVisible);
        Assert.Equal("abc", model.Text);
        Assert.True(model.Escape());
        Assert.Equal("", model.Text);
        Assert.False(model.Escape());
    }

    [Fact]
    public void RemovalSendsOneTokenAndStaysOptimistic()
    {
        TaskCompletionSource answer = new();
        SearchFieldViewModel model = Make(_ => Rich(["a", "b"]), _ => answer.Task);
        model.Open();
        Suggest(model);
        model.Remove(Entry("a"));
        model.Remove(Entry("a"));
        Assert.Equal([HistoryRow("b")], model.Rows);
        Suggest(model);
        Assert.Equal([HistoryRow("b")], model.Rows);
        answer.SetResult();
        _context.Drain();
        Assert.Equal([("t-a", "page")], _feedback);
        Assert.Equal([HistoryRow("b")], model.Rows);
    }

    [Fact]
    public void FailedRemovalRestoresTheRowInPlaceWithAToast()
    {
        SearchFieldViewModel model = Make(_ => Rich(["a", "b"]), _ => Task.FromException(Failure()));
        model.Open();
        Suggest(model);
        model.Remove(Entry("a"));
        _context.Drain();
        Assert.Equal([HistoryRow("a"), HistoryRow("b")], model.Rows);
        Assert.NotNull(_toasts.Message);
    }

    [Theory]
    [InlineData(RemoteFailure.SessionEnded)]
    [InlineData(RemoteFailure.Unauthorized)]
    public void ARejectedRemovalRestoresTheRow(RemoteFailure failure)
    {
        TaskCompletionSource answer = new();
        SearchFieldViewModel model = Make(_ => Rich(["a", "b"]), _ => answer.Task);
        model.Open();
        Suggest(model);
        model.Remove(Entry("a"));
        Assert.Single(model.Rows);
        answer.SetException(new RemoteFailureException(failure));
        _context.Drain();
        Assert.Equal(2, model.Rows.Count);
        Assert.Equal(failure == RemoteFailure.SessionEnded ? null : Strings.GetString(StringKeys.CouldntRemoveTheSearch), _toasts.Message);
    }

    [Fact]
    public void ARefetchDuringAFailingRemovalDoesNotDuplicateTheRow()
    {
        TaskCompletionSource answer = new();
        SearchFieldViewModel model = Make(_ => Rich(["a", "b"]), _ => answer.Task);
        model.Open();
        Suggest(model);
        model.Remove(Entry("a"));
        Suggest(model);
        Assert.Equal([HistoryRow("b")], model.Rows);
        answer.SetException(Failure());
        _context.Drain();
        Assert.Equal([HistoryRow("a"), HistoryRow("b")], model.Rows);
    }

    [Fact]
    public void ResetMidFlightNeitherRestoresNorToasts()
    {
        TaskCompletionSource answer = new();
        SearchFieldViewModel model = Make(_ => Rich(["a"]), _ => answer.Task);
        model.Open();
        Suggest(model);
        model.Remove(Entry("a"));
        model.Reset();
        answer.SetException(Failure());
        _context.Drain();
        Assert.Single(_feedback);
        Assert.Empty(model.Rows);
        Assert.Null(_toasts.Message);
        Assert.Equal("", model.Text);
    }

    [Fact]
    public void ALateResponseCannotReopenAClosedDropdown()
    {
        TaskCompletionSource<SearchSuggestions> answer = new();
        SearchFieldViewModel model = Make(_ => answer.Task);
        model.Edit("a");
        Task suggest = model.SuggestAsync(TestContext.Current.CancellationToken);
        _context.Drain();
        Assert.Single(_inputs);
        model.Close();
        answer.SetResult(new SearchSuggestions(["q"]));
        _context.Drain();
        Assert.True(suggest.IsCompletedSuccessfully);
        Assert.False(model.IsDropdownVisible);
        Assert.Empty(model.Rows);
    }

    [Fact]
    public void FocusNeverOpensTheDropdown()
    {
        SearchFieldViewModel model = Make();
        model.FocusChanged(true);
        Assert.False(model.IsOpen);
    }

    [Fact]
    public void BlurAlwaysCloses()
    {
        SearchFieldViewModel model = Make();
        model.Open();
        model.FocusChanged(false);
        Assert.False(model.IsOpen);
    }

    [Fact]
    public void ExplicitActionsOpenTheDropdown()
    {
        SearchFieldViewModel typing = Make();
        typing.Edit("a");
        Assert.True(typing.IsOpen);
        SearchFieldViewModel opening = Make();
        opening.Open();
        Assert.True(opening.IsOpen);
    }

    [Fact]
    public void AMouseDownOnTheFieldReopensAClosedDropdown()
    {
        SearchFieldViewModel model = Make();
        model.Open();
        model.Close();
        Assert.False(model.IsOpen);
        model.PointerPressed(isOnField: true);
        Assert.True(model.IsOpen);
    }

    [Fact]
    public void AMouseDownElsewhereClosesAndKeepsTheText()
    {
        SearchFieldViewModel model = Make();
        model.Edit("rad");
        model.PointerPressed(isOnField: false);
        Assert.False(model.IsOpen);
        Assert.Equal("rad", model.Text);
    }

    [Fact]
    public void MovingTheHighlightOpensAClosedDropdown()
    {
        SearchFieldViewModel model = Make();
        model.MoveHighlight(1);
        Assert.True(model.IsOpen);
    }

    // ---- Windows: the view asks for suggestions when the key changes ----

    [Fact]
    public void TypingWaitsOutTheDebounceAndTheHistoryDoesNot()
    {
        SearchFieldViewModel model = Make();
        model.Open();
        Suggest(model);
        Assert.Empty(_delays);
        model.Edit("a");
        Suggest(model);
        Assert.Equal([TimeSpan.FromMilliseconds(150)], _delays);
        Assert.Equal(["", "a"], _inputs);
    }

    [Fact]
    public void ACancelledDebounceSendsNothing()
    {
        _delay = Task.Delay;
        SearchFieldViewModel model = Make();
        using CancellationTokenSource source = new();
        model.Edit("a");
        Task suggest = model.SuggestAsync(source.Token);
        source.Cancel();
        Assert.True(_context.WaitUntil(() => suggest.IsCompleted));
        Assert.True(suggest.IsCompletedSuccessfully);
        Assert.Empty(_inputs);
    }

    [Fact]
    public void TheSuggestKeyFollowsTheTextAndTheList()
    {
        SearchFieldViewModel model = Make();
        List<SuggestKey> keys = [];
        model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SearchFieldViewModel.SuggestKey))
            {
                keys.Add(model.SuggestKey);
            }
        };
        model.Edit("a");
        model.Edit("a");
        model.ShowQuery("b");
        Assert.Equal(new SuggestKey("a", true), keys[1]);
        Assert.Equal(new SuggestKey("b", false), keys[^1]);
        Assert.Equal(4, keys.Count);
    }
}
