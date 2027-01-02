using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Components;
using RutaWave.Presentation.Navigation;
using RutaWave.Presentation.NowPlaying;
using Xunit;
using static RutaWave.Presentation.Tests.NowPlaying.Harness;

namespace RutaWave.Presentation.Tests.NowPlaying;

/// <summary>
/// Ctrl+J scrolls Library Songs or History to the playing track; with no listing page and no source page it opens the player page.
/// The macOS UI tests of the same names, over pages that register their list as the real ones do.
/// </summary>
public sealed class ShowCurrentTrackTests : IDisposable
{
    private static readonly Route Album = new Route.Album("MPREb_1");

    private readonly Harness _h = new();
    private readonly NavigationModel _navigation = new();

    public ShowCurrentTrackTests() => _h.Start();

    public void Dispose() => _h.Dispose();

    [Fact]
    public void OpensThePlayerPageWithoutASource()
    {
        _navigation.Push(new Route.Playlist("VLPL1"));
        Play(1);
        ShowCurrentTrack();
        Assert.True(_navigation.IsPlayerPagePresented);
        Assert.Equal(PlayerPageTab.UpNext, _navigation.PlayerPageTab);
    }

    [Fact]
    public void StaysOnLibrarySongs()
    {
        ListPage songs = LibrarySongs();
        Play(2);
        ShowCurrentTrack();
        AssertShown(songs, 1);
    }

    [Fact]
    public void StaysOnHistory()
    {
        ListPage history = History();
        Play(2);
        ShowCurrentTrack();
        AssertShown(history, 2);
    }

    [Fact]
    public void PicksTheNewestHistoryEntry()
    {
        // Track 2 is there again in an older day, and the queue position says nothing about the order of this list.
        ListPage history = History();
        Play(2);
        _h.Player.Queue = [Entry("t7"), Entry("t7"), Entry("t7"), Entry("t7"), Entry("t7"), Entry("t2", current: true)];
        ShowCurrentTrack();
        AssertShown(history, 2);
    }

    [Fact]
    public void ScrollsHistoryToAFarDay()
    {
        ListPage history = History();
        _navigation.Select(SidebarSection.Library);
        _ = LibrarySongs();
        Play(8);
        _navigation.Back();
        ShowCurrentTrack();
        AssertShown(history, 7);
    }

    [Fact]
    public void ClosesThePlayerPageOverLibrarySongs()
    {
        ListPage songs = LibrarySongs();
        Play(2);
        _navigation.IsPlayerPagePresented = true;
        ShowCurrentTrack();
        AssertShown(songs, 1);
    }

    [Fact]
    public void StaysOnLibrarySongsAfterBackFromAnAlbum()
    {
        ListPage songs = LibrarySongs();
        Play(2);
        ListPage album = OpenAlbum();
        _navigation.Back();
        _navigation.ClearReveal(album.Owner);
        ShowCurrentTrack();
        AssertShown(songs, 1);
    }

    [Fact]
    public void FallsBackWhenTheFilterHidesTheTrack()
    {
        ListPage songs = LibrarySongs();
        Play(1);
        songs.Filter = new ListFilter("Track 2");
        ShowCurrentTrack();
        Assert.Null(songs.ScrolledTo);
        Assert.True(_navigation.IsPlayerPagePresented);
    }

    [Fact]
    public void FallsBackOnLibraryAlbumsAfterSongs()
    {
        ListPage library = LibrarySongs();
        Play(2);
        library.Rows = [];
        ShowCurrentTrack();
        Assert.True(_navigation.IsPlayerPagePresented);
    }

    [Fact]
    public void StaysOnLibrarySongsAfterSwitchingSectionsOverAnAlbum()
    {
        ListPage songs = LibrarySongs();
        Play(2);
        _ = OpenAlbum();
        _navigation.Select(SidebarSection.Home);
        _navigation.Select(SidebarSection.Library);
        for (int i = 0; i < 3; i++)
        {
            _navigation.Back();
        }

        Assert.Equal(SidebarSection.Library, _navigation.Selection);
        Assert.Empty(_navigation.PathFor(SidebarSection.Library));
        ShowCurrentTrack();
        AssertShown(songs, 1);
    }

    [Fact]
    public void StaysOnHistoryAfterBackFromAnAlbum()
    {
        ListPage history = History();
        Play(2);
        ListPage album = OpenAlbum();
        _navigation.Back();
        _navigation.ClearReveal(album.Owner);
        ShowCurrentTrack();
        AssertShown(history, 2);
    }

    [Fact]
    public void StaysOnFilteredLibrarySongs()
    {
        ListPage songs = LibrarySongs();
        Play(2);
        songs.Filter = new ListFilter("Track 2");
        ShowCurrentTrack();
        AssertShown(songs, 0);
    }

    [Fact]
    public void FallsBackOnLibraryPlaylistsAfterSongs()
    {
        ListPage library = LibrarySongs();
        Play(2);
        library.Rows = [];
        ShowCurrentTrack();
        Assert.Null(library.ScrolledTo);
        Assert.True(_navigation.IsPlayerPagePresented);
    }

    /// <summary>The bar shows a clicked song before it starts, and Ctrl+J goes to what the bar shows.</summary>
    [Fact]
    public void GoesToAClickedSongBeforeItStarts()
    {
        ListPage songs = LibrarySongs();
        Play(2);
        _h.Model.Play(Item(Songs(5)[4]));
        ShowCurrentTrack();
        AssertShown(songs, 4);
    }

    private static Track[] Songs(params int[] numbers) =>
        [.. numbers.Length == 1
            ? Enumerable.Range(1, numbers[0]).Select(Song)
            : numbers.Select(Song)];

    private static Track Song(int number) => Track($"t{number}") with { Title = $"Track {number} With A Fairly Long Name" };

    private ListPage LibrarySongs()
    {
        _navigation.Select(SidebarSection.Library);
        return Register(Songs(20), page: null);
    }

    private ListPage History()
    {
        Route route = new Route.History();
        _navigation.Push(route);
        return Register(Songs(9, 1, 2, 3, 4, 5, 2, 8), route);
    }

    private ListPage OpenAlbum()
    {
        _navigation.Push(Album);
        return Register(Songs(30, 31), Album);
    }

    private ListPage Register(IReadOnlyList<Track> rows, Route? page)
    {
        ListPage list = new(_h.Model) { Rows = rows };
        _navigation.SetReveal(list.Owner, list.Scroll, page);
        return list;
    }

    private void Play(int number)
    {
        _h.Player.Report(Harness.Song($"t{number}"));
        _h.Settle();
    }

    private void ShowCurrentTrack() => _navigation.ShowCurrentTrack(_h.Model.SourceToReveal);

    private void AssertShown(ListPage page, int row)
    {
        Assert.False(_navigation.IsPlayerPagePresented, "The player page opened");
        Assert.Equal(row, page.ScrolledTo);
    }

    private sealed class ListPage(NowPlayingViewModel nowPlaying)
    {
        public Guid Owner { get; } = Guid.NewGuid();

        public IReadOnlyList<Track> Rows { get; set; } = [];

        public ListFilter Filter { get; set; } = new("");

        public int? ScrolledTo { get; private set; }

        public bool Scroll()
        {
            ScrolledTo = nowPlaying.FirstRowToReveal(Rows.Where(Filter.Matches).Select(song => (VideoId?)song.VideoId));
            return ScrolledTo is not null;
        }
    }
}
