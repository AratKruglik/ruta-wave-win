using RutaWave.Music.Catalog;
using RutaWave.Music.Lyrics;
using RutaWave.Music.Playback;
using RutaWave.Presentation.NowPlaying;
using Xunit;
using static RutaWave.Presentation.Tests.NowPlaying.Harness;

namespace RutaWave.Presentation.Tests.NowPlaying;

/// <summary>What the Lyrics and Related tabs show of the playing track, and the clock of the timed lines.</summary>
public sealed class TrackTabViewModelTests
{
    /// <summary>"one two" from 10 to 14, then "three" from 14 without an end.</summary>
    private static readonly TimedLyrics Timed = new(
        [
            new TimedLyrics.Line("one two", 10, 14, [new TimedLyrics.Word("one", 10, 12), new TimedLyrics.Word("two", 12, 14)]),
            new TimedLyrics.Line("three", 14),
        ],
        Source: null);

    private readonly List<string> _lyricsLoads = [];
    private readonly List<string> _relatedLoads = [];
    private TimedLyrics? _timed = Timed;
    private bool _isFailing;
    private bool _isNextFailing;

    [Fact]
    public void AHiddenTabLoadsNothing()
    {
        using Page page = Open("a", isShown: false);
        Assert.Empty(_lyricsLoads);
        page.Lyrics.IsShown = true;
        page.Settle();
        Assert.Equal(["MPLYa"], _lyricsLoads);
        Assert.Equal(Timed, page.Lyrics.Timed);
    }

    [Fact]
    public void AnotherTrackLoadsItsOwnTabs()
    {
        using Page page = Open("a");
        page.Play("b");
        Assert.Equal(["MPLYa", "MPLYb"], _lyricsLoads);
        Assert.Equal(["MPTRa", "MPTRb"], _relatedLoads);
        Assert.IsType<TabPhase<BrowsePage>.Loaded>(page.Related.State);
    }

    [Fact]
    public void ATrackWithoutRelatedHasNothingToRetry()
    {
        using Page page = Open("a");
        Assert.True(page.Related.HasPage);
        page.Play("bare");
        Assert.IsType<TabPhase<BrowsePage>.Empty>(page.Related.State);
        Assert.False(page.Related.HasPage);
        Assert.IsType<TabPhase<LyricsContent>.Empty>(page.Lyrics.State);
    }

    [Fact]
    public void RetryLoadsAgain()
    {
        _isFailing = true;
        using Page page = Open("a");
        Assert.IsType<TabPhase<LyricsContent>.Failed>(page.Lyrics.State);
        Assert.IsType<TabPhase<BrowsePage>.Failed>(page.Related.State);
        _isFailing = false;
        page.Lyrics.Retry();
        page.Related.Retry();
        page.Settle();
        Assert.IsType<TabPhase<LyricsContent>.Loaded>(page.Lyrics.State);
        Assert.IsType<TabPhase<BrowsePage>.Loaded>(page.Related.State);
    }

    [Fact]
    public void RetryLoadsTheDetailsOfTheTrackWhenTheyFailed()
    {
        _isNextFailing = true;
        using Page page = Open("a");
        Assert.IsType<TabPhase<LyricsContent>.Failed>(page.Lyrics.State);
        Assert.Empty(_lyricsLoads);
        _isNextFailing = false;
        page.Lyrics.Retry();
        page.Settle();
        Assert.IsType<TabPhase<LyricsContent>.Loaded>(page.Lyrics.State);
    }

    [Fact]
    public void AResetLoadsAgain()
    {
        using Page page = Open("a");
        page.Tabs.Reset();
        page.Settle();
        Assert.Equal(["MPLYa", "MPLYa"], _lyricsLoads);
        Assert.Equal(["MPTRa", "MPTRa"], _relatedLoads);
    }

    [Fact]
    public void TheCurrentLineFollowsThePlayer()
    {
        using Page page = Open("a");
        Assert.Null(page.Lyrics.CurrentLine);
        page.At(10);
        Assert.Equal(0, page.Lyrics.CurrentLine);
        page.At(20);
        Assert.Equal(1, page.Lyrics.CurrentLine);
        page.At(3);
        Assert.Null(page.Lyrics.CurrentLine);
    }

    [Fact]
    public void AnAdDoesNotMoveTheLines()
    {
        using Page page = Open("a");
        page.At(10);
        page.Harness.Player.IsAd = true;
        page.Harness.Emit(new PlaybackEvent.AdChanged(true));
        page.At(25);
        Assert.Equal(0, page.Lyrics.CurrentLine);
        int sent = page.Harness.Player.Sent.Count;
        page.Lyrics.Seek(14);
        Assert.Equal(sent, page.Harness.Player.Sent.Count);
    }

    [Fact]
    public void AClickSeeks()
    {
        using Page page = Open("a");
        page.Lyrics.Seek(14);
        Assert.Equal(new PlayerCommand.Seek(14), page.Harness.Player.Last);
    }

    [Fact]
    public void TheClockRunsOnlyForKaraokeThatPlaysInSight()
    {
        using Page page = Open("a");
        Assert.False(page.Lyrics.IsClockRunning);
        page.Harness.Preferences.KaraokeEnabled = true;
        Assert.True(page.Lyrics.IsKaraoke);
        Assert.True(page.Lyrics.IsClockRunning);

        page.Lyrics.IsShown = false;
        Assert.False(page.Lyrics.IsClockRunning);
        page.Lyrics.IsShown = true;
        page.Settle();
        Assert.True(page.Lyrics.IsClockRunning);

        page.Harness.Player.IsPaused = true;
        page.Harness.Emit(new PlaybackEvent.PlaybackChanged(true, 0));
        Assert.False(page.Lyrics.IsClockRunning);

        page.Harness.Player.IsPaused = false;
        page.Harness.Emit(new PlaybackEvent.PlaybackChanged(false, 0));
        Assert.True(page.Lyrics.IsClockRunning);
        _timed = null;
        page.Play("b");
        Assert.False(page.Lyrics.IsClockRunning);
    }

    [Fact]
    public void KaraokeRunsOnBetweenTheReportsOfThePlayer()
    {
        using Page page = Open("a");
        page.Harness.Preferences.KaraokeEnabled = true;
        page.At(13.8);
        Assert.Equal(0, page.Lyrics.CurrentLine);
        page.Harness.Clock.Advance(TimeSpan.FromSeconds(0.25));
        page.Lyrics.Tick();
        Assert.Equal(14.05, page.Lyrics.Time, 6);
        Assert.Equal(1, page.Lyrics.CurrentLine);

        // A seek back is followed at once.
        page.At(11);
        Assert.Equal(11, page.Lyrics.Time);
        Assert.Equal(0, page.Lyrics.CurrentLine);
    }

    [Theory]
    [InlineData(9, false, 0, 0)]
    [InlineData(11, false, 0.5, 0)]
    [InlineData(13, false, 1, 0.5)]
    [InlineData(13, true, 1, 1)]
    public void WordsFillInTime(double time, bool isStepped, double first, double second)
    {
        using Page page = Open("a");
        page.At(time);
        Assert.Equal(first, page.Lyrics.ProgressOf(Timed.Lines[0].Words[0], isStepped));
        Assert.Equal(second, page.Lyrics.ProgressOf(Timed.Lines[0].Words[1], isStepped));
    }

    [Fact]
    public void OnlyEstimatedKaraokeIsMarkedAsEstimated()
    {
        using Page page = Open("a");
        Assert.False(page.Lyrics.IsTimingEstimated);
        page.Harness.Preferences.KaraokeEnabled = true;
        Assert.True(page.Lyrics.IsTimingEstimated);
        _timed = Timed with { Timing = TimedLyrics.TimingKind.Measured };
        page.Play("b");
        Assert.False(page.Lyrics.IsTimingEstimated);
    }

    private Page Open(string id, bool isShown = true)
    {
        Harness harness = new(watchNext: (target, _) =>
        {
            string video = target.VideoId!.Value.RawValue;
            return _isNextFailing ? Task.FromException<WatchNext>(new HttpRequestException())
                : Task.FromResult(video == "bare" ? Next(video) : Next(video, lyrics: "MPLY" + video, related: "MPTR" + video));
        });
        TrackTabsModel tabs = new(new TrackTabsLoader(
            (browseId, _) =>
            {
                _lyricsLoads.Add(browseId);
                return _isFailing ? Task.FromException<Lyrics?>(new HttpRequestException()) : Task.FromResult<Lyrics?>(new Lyrics("la", null));
            },
            (_, _) => Task.FromResult(_timed),
            (browseId, _) =>
            {
                _relatedLoads.Add(browseId);
                return _isFailing ? Task.FromException<BrowsePage>(new HttpRequestException())
                    : Task.FromResult(new BrowsePage(null, [], new Page<Shelf>([new Shelf("S", ShelfLayout.Rows, [])], Continuation: null)));
            }));
        Page page = new(
            harness,
            tabs,
            new LyricsViewModel(harness.Model, tabs, harness.Preferences, harness.Clock) { IsShown = isShown },
            new RelatedViewModel(harness.Model, tabs) { IsShown = isShown });
        harness.Start();
        page.Play(id);
        return page;
    }

    private sealed record Page(Harness Harness, TrackTabsModel Tabs, LyricsViewModel Lyrics, RelatedViewModel Related) : IDisposable
    {
        public void Settle() => Harness.Settle();

        public void Play(string id)
        {
            Harness.Player.Report(Song(id));
            Settle();
        }

        public void At(double elapsed)
        {
            Harness.Player.Elapsed = elapsed;
            Harness.Emit(new PlaybackEvent.TimeChanged(elapsed));
        }

        public void Dispose()
        {
            Lyrics.Dispose();
            Related.Dispose();
            Harness.Dispose();
        }
    }
}
