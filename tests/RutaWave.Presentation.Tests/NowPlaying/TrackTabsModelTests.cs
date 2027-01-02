using RutaWave.Music.Catalog;
using RutaWave.Music.Lyrics;
using RutaWave.Music.SharedKernel;
using RutaWave.Music.Tests.Library;
using RutaWave.Presentation.NowPlaying;
using RutaWave.Presentation.Tests.Account;
using Xunit;

namespace RutaWave.Presentation.Tests.NowPlaying;

/// <summary>The macOS <c>TrackTabsModelTests</c> and <c>TrackTabsLyricsPhaseTests</c>.</summary>
public sealed class TrackTabsModelTests : IDisposable
{
    private static readonly TimedLyrics TimedFixture = new([new TimedLyrics.Line("a", 1)], "Source: Test");

    private readonly SingleThreadedContext _context = SingleThreadedContext.Install();
    private readonly List<string> _lyrics = [];
    private readonly List<string> _timed = [];
    private readonly List<string> _related = [];
    private readonly TaskCompletionSource _gate = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _context.Dispose();

    [Fact]
    public void MissingLyricsAreEmpty()
    {
        TrackTabsModel model = MakeModel(lyrics: _ => Task.FromResult<Lyrics?>(null));
        Load(model.LoadLyricsAsync("a", Token));
        Assert.IsType<TabPhase<Lyrics>.Empty>(model.Lyrics?.Phase);
    }

    [Fact]
    public void AFailureCanBeRetried()
    {
        int calls = 0;
        TrackTabsModel model = MakeModel(lyrics: _ =>
            ++calls == 1 ? Task.FromException<Lyrics?>(new InvalidOperationException()) : Task.FromResult<Lyrics?>(new Lyrics("la", "src")));
        Load(model.LoadLyricsAsync("a", Token));
        Assert.IsType<TabPhase<Lyrics>.Failed>(model.Lyrics?.Phase);
        Load(model.LoadLyricsAsync("a", Token));
        Assert.Equal("src", Assert.IsType<TabPhase<Lyrics>.Loaded>(model.Lyrics?.Phase).Value.Source);
    }

    [Fact]
    public void ALateResponseForAnotherTrackIsDropped()
    {
        TrackTabsModel model = MakeModel(lyrics: async id =>
        {
            if (id == "A")
            {
                await _gate.Task;
            }

            return new Lyrics(id, null);
        });
        Task first = model.LoadLyricsAsync("A", Token);
        _context.Drain();
        Load(model.LoadLyricsAsync("B", Token));
        _gate.SetResult();
        Load(first);
        Assert.Equal("B", model.Lyrics?.Id);
        Assert.Equal("B", Assert.IsType<TabPhase<Lyrics>.Loaded>(model.Lyrics?.Phase).Value.Text);
    }

    [Fact]
    public void ASettledTrackIsNotFetchedTwice()
    {
        TrackTabsModel model = MakeModel();
        Load(model.LoadLyricsAsync("a", Token));
        Load(model.LoadLyricsAsync("a", Token));
        Load(model.LoadRelatedAsync("a", Token));
        Load(model.LoadRelatedAsync("a", Token));
        Assert.Equal((1, 1, 1), (_lyrics.Count, _timed.Count, _related.Count));
    }

    [Fact]
    public void RelatedWithNothingToShowIsEmpty()
    {
        TrackTabsModel model = MakeModel(related: _ => Task.FromResult(Page(shelves: 0)));
        Load(model.LoadRelatedAsync("a", Token));
        Assert.IsType<TabPhase<BrowsePage>.Empty>(model.Related?.Phase);
    }

    [Fact]
    public void DiscardedEmptyRelatedLoadsAgain()
    {
        TrackTabsModel model = MakeModel(related: _ => Task.FromResult(Page(shelves: 0)));
        Load(model.LoadRelatedAsync("a", Token));
        model.DiscardRelated();
        Load(model.LoadRelatedAsync("a", Token));
        Assert.Equal(2, _related.Count);
    }

    [Fact]
    public void RelatedThatIsNotAMusicPageIsEmpty()
    {
        TrackTabsModel model = MakeModel(related: _ => Task.FromException<BrowsePage>(new RemoteException(RemoteFailure.UnreadableResponse)));
        Load(model.LoadRelatedAsync("a", Token));
        Assert.IsType<TabPhase<BrowsePage>.Empty>(model.Related?.Phase);
    }

    [Fact]
    public void RelatedNetworkFailureStaysFailed()
    {
        TrackTabsModel model = MakeModel(related: _ => Task.FromException<BrowsePage>(new HttpRequestException()));
        Load(model.LoadRelatedAsync("a", Token));
        Assert.IsType<TabPhase<BrowsePage>.Failed>(model.Related?.Phase);
    }

    [Fact]
    public void RelatedWithOnlyAboutIsLoaded()
    {
        TrackTabsModel model = MakeModel(related: _ => Task.FromResult(Page(shelves: 0, about: "bio")));
        Load(model.LoadRelatedAsync("a", Token));
        Assert.IsType<TabPhase<BrowsePage>.Loaded>(model.Related?.Phase);
    }

    [Fact]
    public void ResetDropsALateResponseAndBumpsTheGeneration()
    {
        TrackTabsModel model = MakeModel(lyrics: async _ =>
        {
            await _gate.Task;
            return new Lyrics("late", null);
        });
        Task load = model.LoadLyricsAsync("a", Token);
        _context.Drain();
        Assert.NotNull(model.Lyrics);
        int before = model.Generation;
        model.Reset();
        _gate.SetResult();
        Load(load);
        Assert.Null(model.Lyrics);
        Assert.Equal(before + 1, model.Generation);
    }

    [Fact]
    public void PlainShowsFirstThenTimedSwapsIn()
    {
        TrackTabsModel model = MakeModel(timed: LateTimed);
        Task load = model.LoadLyricsAsync("a", Token);
        _context.Drain();
        LyricsContent before = Content(model);
        Assert.NotNull(before.Plain);
        Assert.Null(before.Timed);
        _gate.SetResult();
        Load(load);
        Assert.Equal(TimedFixture, Content(model).Timed);
    }

    [Fact]
    public void TimedArrivingFirstIsHeldUntilPlainSettles()
    {
        TrackTabsModel model = MakeModel(
            lyrics: async _ =>
            {
                await _gate.Task;
                return new Lyrics("la", null);
            },
            timed: _ => Task.FromResult<TimedLyrics?>(TimedFixture));
        Task load = model.LoadLyricsAsync("a", Token);
        _context.Drain();
        Assert.IsType<TabPhase<LyricsContent>.Loading>(model.LyricsPhase("a"));
        _gate.SetResult();
        Load(load);
        Assert.NotNull(Content(model).Plain);
        Assert.Equal(TimedFixture, Content(model).Timed);
    }

    [Fact]
    public void MissingPlainWithPendingTimedIsLoadingThenTimedOnly()
    {
        TrackTabsModel model = MakeModel(lyrics: _ => Task.FromResult<Lyrics?>(null), timed: LateTimed);
        Task load = model.LoadLyricsAsync("a", Token);
        _context.Drain();
        Assert.IsType<TabPhase<LyricsContent>.Loading>(model.LyricsPhase("a"));
        _gate.SetResult();
        Load(load);
        Assert.Null(Content(model).Plain);
        Assert.Equal(TimedFixture, Content(model).Timed);
    }

    [Fact]
    public void NothingAnywhereIsEmpty()
    {
        TrackTabsModel model = MakeModel(lyrics: _ => Task.FromResult<Lyrics?>(null));
        Load(model.LoadLyricsAsync("a", Token));
        Assert.IsType<TabPhase<LyricsContent>.Empty>(model.LyricsPhase("a"));
    }

    [Fact]
    public void ATimedFailureFallsBackToPlain()
    {
        TrackTabsModel model = MakeModel(timed: _ => Task.FromException<TimedLyrics?>(new InvalidOperationException()));
        Load(model.LoadLyricsAsync("a", Token));
        Assert.NotNull(Content(model).Plain);
        Assert.Null(Content(model).Timed);
    }

    [Fact]
    public void APlainFailureIgnoresTimed()
    {
        TrackTabsModel model = MakeModel(
            lyrics: _ => Task.FromException<Lyrics?>(new InvalidOperationException()),
            timed: _ => Task.FromResult<TimedLyrics?>(TimedFixture));
        Load(model.LoadLyricsAsync("a", Token));
        Assert.IsType<TabPhase<LyricsContent>.Failed>(model.LyricsPhase("a"));
    }

    [Fact]
    public void ResetDropsALateTimedReply()
    {
        TrackTabsModel model = MakeModel(timed: LateTimed);
        Task load = model.LoadLyricsAsync("a", Token);
        _context.Drain();
        model.Reset();
        _gate.SetResult();
        Load(load);
        Assert.Null(model.TimedLyrics);
    }

    [Fact]
    public void ACancelledTimedLoadIsRefetchedWithoutRefetchingPlain()
    {
        TrackTabsModel model = MakeModel(timed: LateTimed);
        using CancellationTokenSource cancellation = new();
        Task load = model.LoadLyricsAsync("a", cancellation.Token);
        _context.Drain();
        cancellation.Cancel();
        _gate.SetResult();
        Load(load);
        Assert.Null(Content(model).Timed);
        Load(model.LoadLyricsAsync("a", Token));
        Assert.Equal((1, 2), (_lyrics.Count, _timed.Count));
        Assert.Equal(TimedFixture, Content(model).Timed);
    }

    private static LyricsContent Content(TrackTabsModel model) =>
        Assert.IsType<TabPhase<LyricsContent>.Loaded>(model.LyricsPhase("a")).Value;

    private static BrowsePage Page(int shelves = 1, string? about = null) => new(
        null,
        [],
        new Page<Shelf>([.. Enumerable.Repeat(new Shelf("S", ShelfLayout.Cards, []), shelves)], Continuation: null),
        about is null ? null : new DescriptionShelf("About", about));

    private async Task<TimedLyrics?> LateTimed(string id)
    {
        await _gate.Task;
        return TimedFixture;
    }

    private void Load(Task load)
    {
        _context.Drain();
        Assert.True(load.IsCompletedSuccessfully);
    }

    private TrackTabsModel MakeModel(
        Func<string, Task<Lyrics?>>? lyrics = null,
        Func<string, Task<TimedLyrics?>>? timed = null,
        Func<string, Task<BrowsePage>>? related = null) => new(new TrackTabsLoader(
            (id, _) =>
            {
                _lyrics.Add(id);
                return lyrics?.Invoke(id) ?? Task.FromResult<Lyrics?>(new Lyrics("la", null));
            },
            (id, _) =>
            {
                _timed.Add(id);
                return timed?.Invoke(id) ?? Task.FromResult<TimedLyrics?>(null);
            },
            (id, _) =>
            {
                _related.Add(id);
                return related?.Invoke(id) ?? Task.FromResult(Page());
            }));
}
