using RutaWave.Music.Catalog;
using RutaWave.Music.Lyrics;
using RutaWave.Music.Playback;
using RutaWave.Presentation.Navigation;
using RutaWave.Presentation.NowPlaying;
using Xunit;
using static RutaWave.Presentation.Tests.NowPlaying.Harness;

namespace RutaWave.Presentation.Tests.NowPlaying;

public sealed class PlayerPageViewModelTests
{
    private readonly NavigationModel _navigation = new();

    [Fact]
    public void EscClearsTheSelectionAndThenCloses()
    {
        using Harness h = new();
        using PlayerPageViewModel page = Make(h);
        Assert.False(page.Escape());

        _navigation.IsPlayerPagePresented = true;
        page.UpNext.Selection.SelectAll();
        Assert.True(page.Escape());
        Assert.Equal(0, page.UpNext.Selection.Count);
        Assert.True(_navigation.IsPlayerPagePresented);
        Assert.True(page.Escape());
        Assert.False(_navigation.IsPlayerPagePresented);
    }

    [Fact]
    public void ClosingOrAnotherTabClearsTheSelection()
    {
        using Harness h = new();
        using PlayerPageViewModel page = Make(h);
        _navigation.IsPlayerPagePresented = true;
        page.UpNext.Selection.SelectAll();
        page.SelectTab(PlayerPageTab.Related);
        Assert.Equal(PlayerPageTab.Related, _navigation.PlayerPageTab);
        Assert.Equal(0, page.UpNext.Selection.Count);

        page.UpNext.Selection.SelectAll();
        _navigation.Back();
        Assert.Equal(0, page.UpNext.Selection.Count);
    }

    [Fact]
    public void ATrackWithoutLyricsHasNoLyricsTab()
    {
        using Harness h = new(watchNext: (target, _) => Task.FromResult(
            Next(target.VideoId!.Value.RawValue, lyrics: target.VideoId == Id("sung") ? "MPLYt1" : null)));
        using PlayerPageViewModel page = Make(h);
        Assert.True(page.IsEnabled(PlayerPageTab.Lyrics));
        Play(h, "sung");
        page.SelectTab(PlayerPageTab.Lyrics);
        Assert.Equal(PlayerPageTab.Lyrics, _navigation.PlayerPageTab);

        Play(h, "instrumental");
        Assert.False(page.IsEnabled(PlayerPageTab.Lyrics));
        Assert.True(page.IsEnabled(PlayerPageTab.Related));
        Assert.Equal(PlayerPageTab.UpNext, _navigation.PlayerPageTab);
        page.SelectTab(PlayerPageTab.Lyrics);
        Assert.Equal(PlayerPageTab.UpNext, _navigation.PlayerPageTab);
    }

    [Fact]
    public void TheLastTabIsRemembered()
    {
        using Harness h = new();
        using PlayerPageViewModel page = Make(h);
        _navigation.IsPlayerPagePresented = true;
        page.SelectTab(PlayerPageTab.Related);
        page.Close();
        Assert.False(_navigation.IsPlayerPagePresented);
        _navigation.IsPlayerPagePresented = true;
        Assert.Equal(PlayerPageTab.Related, _navigation.PlayerPageTab);
    }

    [Fact]
    public void OnlyTheTabInSightIsShown()
    {
        using Harness h = new();
        using PlayerPageViewModel page = Make(h);
        page.SelectTab(PlayerPageTab.Lyrics);
        Assert.False(page.Lyrics.IsShown);
        page.IsVisible = true;
        Assert.Equal((true, true, false), (page.UpNext.IsPageVisible, page.Lyrics.IsShown, page.Related.IsShown));
        page.SelectTab(PlayerPageTab.Related);
        Assert.Equal((false, true), (page.Lyrics.IsShown, page.Related.IsShown));
        page.IsVisible = false;
        Assert.Equal((false, false), (page.UpNext.IsPageVisible, page.Related.IsShown));
    }

    [Theory]
    [InlineData(1000, 800, false, 560, 560)]
    [InlineData(300, 800, false, 300, 300)]
    [InlineData(1000, 320, false, 320, 320)]
    [InlineData(1000, 800, true, 560, 315)]
    [InlineData(-5, 800, false, 0, 0)]
    public void TheArtworkFitsItsColumn(double width, double height, bool isVideo, double expectedWidth, double expectedHeight) =>
        Assert.Equal((expectedWidth, expectedHeight), PlayerPageViewModel.ArtworkSize(width, height, isVideo, max: 560));

    private static void Play(Harness h, string id)
    {
        h.Player.Report(Song(id));
        h.Settle();
    }

    private PlayerPageViewModel Make(Harness h)
    {
        h.Player.Queue = [Entry("a", current: true), Entry("b")];
        h.Start();
        h.Emit(new PlaybackEvent.QueueChanged([Entry("a", current: true), Entry("b")]));
        TrackTabsModel tabs = new(new TrackTabsLoader(
            (_, _) => Task.FromResult<Lyrics?>(null),
            (_, _) => Task.FromResult<TimedLyrics?>(null),
            (_, _) => Task.FromResult(new BrowsePage(null, [], new Page<Shelf>([], Continuation: null)))));
        return new PlayerPageViewModel(h.Model, _navigation, tabs, h.Preferences, h.Clock);
    }
}
