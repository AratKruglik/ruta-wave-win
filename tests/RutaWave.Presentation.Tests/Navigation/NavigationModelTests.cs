using System.Text;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Navigation;
using Xunit;

namespace RutaWave.Presentation.Tests.Navigation;

public sealed class NavigationModelTests
{
    public static TheoryData<SidebarSection> AllSections => [.. Enum.GetValues<SidebarSection>()];

    [Fact]
    public void ShowCurrentTrackScrollsTheVisiblePageWhenItListsTheRow()
    {
        NavigationModel model = new();
        int scrolls = 0;
        model.SetReveal(Guid.NewGuid(), scroll: () => { scrolls += 1; return true; });
        model.ShowCurrentTrack(new Route.Playlist("VLPL1"));
        Assert.Equal(1, scrolls);
        Assert.Empty(model.PathFor(model.Selection));
        Assert.False(model.IsRevealPending);
        Assert.False(model.IsPlayerPagePresented);
    }

    [Fact]
    public void ACoveredPageKeepsItsRevealButNeverAnswersForThePageAboveIt()
    {
        NavigationModel model = new();
        int scrolls = 0;
        model.Push(new Route.History());
        // A rebuilt stack shows the covered root while the path already holds the page above it.
        model.SetReveal(Guid.NewGuid(), scroll: () => { scrolls += 1; return true; });
        model.ShowCurrentTrack(null);
        Assert.Equal(0, scrolls);
        Assert.True(model.IsPlayerPagePresented);

        Guid cover = Guid.NewGuid();
        model.SetReveal(cover, page: new Route.History(), scroll: () => false);
        model.SetPath([], model.Selection);
        model.ClearReveal(cover);
        model.ShowCurrentTrack(null);
        Assert.Equal(1, scrolls);
    }

    [Fact]
    public void AReplacedPageKeepsItsReveal()
    {
        NavigationModel model = new();
        int scrolls = 0;
        model.Push(new Route.Playlist("VLPL1"));
        model.SetReveal(Guid.NewGuid(), page: new Route.Playlist("VLPL1"), scroll: () => { scrolls += 1; return true; });
        model.ReplaceLast(new Route.Playlist("VLPL2"));
        model.ShowCurrentTrack(null);
        Assert.Equal(1, scrolls);
    }

    [Fact]
    public void RevealsStayWithTheirSectionAndStackPosition()
    {
        NavigationModel model = new();
        List<string> answered = [];
        model.SetReveal(Guid.NewGuid(), scroll: () => { answered.Add("home"); return true; });
        model.Select(SidebarSection.Library);
        model.SetReveal(Guid.NewGuid(), scroll: () => { answered.Add("library"); return true; });
        model.ShowCurrentTrack(null);
        model.Select(SidebarSection.Home);
        model.ShowCurrentTrack(null);

        // The same page twice in one stack: the upper copy answers until it goes, then the lower one does.
        Route album = new Route.Album("MPREb1");
        Guid upper = Guid.NewGuid();
        Guid middle = Guid.NewGuid();
        model.Push(album);
        model.SetReveal(Guid.NewGuid(), page: album, scroll: () => { answered.Add("lower"); return true; });
        model.Push(new Route.History());
        model.SetReveal(middle, page: new Route.History(), scroll: () => true);
        model.Push(album);
        model.SetReveal(upper, page: album, scroll: () => { answered.Add("upper"); return true; });
        model.ClearReveal(middle);
        model.ShowCurrentTrack(null);
        model.SetPath([album], model.Selection);
        model.ClearReveal(upper);
        model.ShowCurrentTrack(null);

        Assert.Equal(["library", "home", "upper", "lower"], answered);
        Assert.False(model.IsPlayerPagePresented);
    }

    // The sidebar's arrow keys replace the visible playlist, which can also sit lower in the same stack.
    [Fact]
    public void ReplacingAPageLeavesTheCoveredCopyOfItItsReveal()
    {
        NavigationModel model = new();
        Route playlist = new Route.Playlist("VLPL1");
        int scrolls = 0;
        model.Push(playlist);
        model.SetReveal(Guid.NewGuid(), page: playlist, scroll: () => { scrolls += 1; return true; });
        model.Push(new Route.Album("MPREb1"));
        model.Push(playlist);
        Guid top = Guid.NewGuid();
        model.SetReveal(top, page: playlist, scroll: () => false);
        model.ReplaceLast(new Route.Playlist("VLPL2"));
        model.ClearReveal(top);
        model.SetPath([playlist], model.Selection);
        model.ShowCurrentTrack(playlist);
        Assert.Equal(1, scrolls);
        Assert.False(model.IsPlayerPagePresented);
    }

    // A rebuilt stack registers its pages top first.
    [Fact]
    public void ARebuiltStackStillKnowsWhichCopyIsOnTop()
    {
        NavigationModel model = new();
        Route playlist = new Route.Playlist("VLPL1");
        List<string> answered = [];
        model.Push(playlist);
        model.Push(new Route.Album("MPREb1"));
        model.Push(playlist);
        Guid top = Guid.NewGuid();
        model.SetReveal(top, page: playlist, scroll: () => { answered.Add("top"); return true; });
        model.SetReveal(Guid.NewGuid(), page: playlist, scroll: () => { answered.Add("lower"); return true; });
        model.ShowCurrentTrack(null);
        model.ReplaceLast(new Route.Playlist("VLPL2"));
        model.ClearReveal(top);
        model.SetPath([playlist], model.Selection);
        model.ShowCurrentTrack(null);
        Assert.Equal(["top", "lower"], answered);
    }

    [Fact]
    public void ShowCurrentTrackOpensTheSourceAndScrollsOnceLoaded()
    {
        NavigationModel model = new();
        model.SetReveal(Guid.NewGuid(), scroll: () => false);
        model.ShowCurrentTrack(new Route.Playlist("VLPL1"));
        Assert.Equal<Route>([new Route.Playlist("VLPL1")], model.PathFor(model.Selection));
        Assert.True(model.IsRevealPending);
        model.RevealDone();
        Assert.False(model.IsRevealPending);
    }

    [Fact]
    public void ShowCurrentTrackFallsBackToThePlayerPage()
    {
        NavigationModel model = new();
        model.ShowCurrentTrack(null);
        Assert.True(model.IsPlayerPagePresented);

        NavigationModel onSource = new();
        onSource.Push(new Route.Playlist("VLPL1"));
        onSource.ShowCurrentTrack(new Route.Playlist("VLPL1"));
        Assert.Single(onSource.PathFor(onSource.Selection));
        Assert.True(onSource.IsPlayerPagePresented);
    }

    [Fact]
    public void TogglePlayerPageOpensSwitchesAndCloses()
    {
        NavigationModel model = new();
        model.TogglePlayerPage(PlayerPageTab.Lyrics);
        Assert.True(model.IsPlayerPagePresented && model.PlayerPageTab == PlayerPageTab.Lyrics);
        model.TogglePlayerPage(PlayerPageTab.UpNext);
        Assert.True(model.IsPlayerPagePresented && model.PlayerPageTab == PlayerPageTab.UpNext);
        model.TogglePlayerPage(PlayerPageTab.UpNext);
        Assert.False(model.IsPlayerPagePresented);
    }

    [Fact]
    public void ThePlayerPageTabSurvivesClosingAndNavigation()
    {
        NavigationModel model = new();
        model.TogglePlayerPage(PlayerPageTab.Related);
        model.Select(SidebarSection.Library);
        model.Push(new Route.Playlist("VLPL1"));
        Assert.Equal(PlayerPageTab.Related, model.PlayerPageTab);
        model.IsPlayerPagePresented = true;
        Assert.Equal(PlayerPageTab.Related, model.PlayerPageTab);
    }

    [Fact]
    public void ShowCurrentTrackOpensUpNextWhateverTabWasLast()
    {
        NavigationModel model = new();
        model.PlayerPageTab = PlayerPageTab.Lyrics;
        model.ShowCurrentTrack(null);
        Assert.True(model.IsPlayerPagePresented && model.PlayerPageTab == PlayerPageTab.UpNext);
    }

    [Fact]
    public void AClearedRevealIsNotCalledAndAnotherPushDropsThePendingReveal()
    {
        NavigationModel model = new();
        Guid owner = Guid.NewGuid();
        int scrolls = 0;
        model.SetReveal(owner, scroll: () => { scrolls += 1; return true; });
        model.ClearReveal(Guid.NewGuid());
        model.ClearReveal(owner);
        model.ShowCurrentTrack(new Route.Playlist("VLPL1"));
        Assert.Equal(0, scrolls);
        Assert.True(model.IsRevealPending);
        model.Push(new Route.Artist("UC1"));
        Assert.False(model.IsRevealPending);
    }

    [Fact]
    public void PushThenBackThenForward()
    {
        NavigationModel model = new();
        model.Push(new Route.Album("a"));
        model.Push(new Route.Artist("b"));
        model.Back();
        Assert.Equal<Route>([new Route.Album("a")], model.PathFor(SidebarSection.Home));
        Assert.True(model.CanGoForward);
        model.Forward();
        Assert.Equal<Route>([new Route.Album("a"), new Route.Artist("b")], model.PathFor(SidebarSection.Home));
        Assert.False(model.CanGoForward);
    }

    [Fact]
    public void PushClearsForward()
    {
        NavigationModel model = new();
        model.Push(new Route.Album("a"));
        model.Back();
        model.Push(new Route.Artist("b"));
        Assert.False(model.CanGoForward);
    }

    [Fact]
    public void SystemPopFeedsForward()
    {
        NavigationModel model = new();
        model.Push(new Route.Album("a"));
        model.Push(new Route.Artist("b"));
        model.SetPath([], SidebarSection.Home);
        Assert.True(model.CanGoForward);
        model.Forward();
        model.Forward();
        Assert.Equal<Route>([new Route.Album("a"), new Route.Artist("b")], model.PathFor(SidebarSection.Home));
    }

    [Fact]
    public void UnrelatedPathReplacementClearsForward()
    {
        NavigationModel model = new();
        model.Push(new Route.Album("a"));
        model.Back();
        model.SetPath([new Route.History()], SidebarSection.Home);
        Assert.False(model.CanGoForward);
    }

    [Fact]
    public void ReselectingPopsToRootAndRequestsScroll()
    {
        NavigationModel model = new();
        model.Push(new Route.Album("a"));
        model.Back();
        model.Push(new Route.Artist("b"));
        model.Select(SidebarSection.Home);
        Assert.Empty(model.PathFor(SidebarSection.Home));
        Assert.True(model.CanGoForward);
        Assert.Equal(1, model.ScrollToTopRequests[SidebarSection.Home]);
        model.Forward();
        Assert.Equal<Route>([new Route.Artist("b")], model.PathFor(SidebarSection.Home));
    }

    [Fact]
    public void ReselectingAtRootKeepsForward()
    {
        NavigationModel model = new();
        model.Push(new Route.Album("a"));
        model.Back();
        model.Select(SidebarSection.Home);
        Assert.True(model.CanGoForward);
    }

    [Fact]
    public void SwitchingSectionKeepsStacks()
    {
        NavigationModel model = new();
        model.Push(new Route.Album("a"));
        model.Select(SidebarSection.Explore);
        model.Push(new Route.Explore(new ExploreRoute.Charts()));
        model.Select(SidebarSection.Home);
        Assert.Equal<Route>([new Route.Album("a")], model.PathFor(SidebarSection.Home));
        Assert.Equal<Route>([new Route.Explore(new ExploreRoute.Charts())], model.PathFor(SidebarSection.Explore));
    }

    [Fact]
    public void BackAndForwardCrossSections()
    {
        NavigationModel model = new();
        model.Select(SidebarSection.Library);
        model.Select(SidebarSection.Explore);
        model.Select(SidebarSection.Podcasts);
        Assert.True(model.CanGoBack);
        model.Back();
        Assert.Equal(SidebarSection.Explore, model.Selection);
        model.Back();
        Assert.Equal(SidebarSection.Library, model.Selection);
        model.Forward();
        model.Forward();
        Assert.Equal(SidebarSection.Podcasts, model.Selection);
        Assert.False(model.CanGoForward);
    }

    [Fact]
    public void BackReturnsToTheVisitedSectionRatherThanDownTheRememberedStack()
    {
        NavigationModel model = new();
        model.Push(new Route.History());
        model.Select(SidebarSection.Explore);
        model.Select(SidebarSection.Home);
        model.Back();
        Assert.Equal(SidebarSection.Explore, model.Selection);
        model.Back();
        Assert.Equal(SidebarSection.Home, model.Selection);
        Assert.Equal<Route>([new Route.History()], model.PathFor(SidebarSection.Home));
    }

    [Fact]
    public void ASearchFilterStepBackAfterASectionSwitchStaysInItsSection()
    {
        NavigationModel model = new();
        model.Select(SidebarSection.Explore);
        Route all = new Route.Search("a", null);
        model.Push(all);
        model.Push(new Route.Search("a", "songs"));
        Assert.True(model.IsShowingSearch);
        model.SetPath([all], SidebarSection.Explore);
        Assert.Equal(SidebarSection.Explore, model.Selection);
        Assert.Equal([all], model.PathFor(SidebarSection.Explore));
        model.Back();
        Assert.Empty(model.PathFor(SidebarSection.Explore));
        model.Back();
        Assert.Equal(SidebarSection.Home, model.Selection);
        Assert.False(model.IsShowingSearch);
    }

    [Fact]
    public void SigningOutDropsTheAccountScreensFromHistory()
    {
        NavigationModel model = new();
        model.Select(SidebarSection.Library);
        model.Select(SidebarSection.Explore);
        model.DropAccountRoutes();
        model.Back();
        Assert.Equal(SidebarSection.Home, model.Selection);
        Assert.False(model.CanGoBack);
    }

    [Fact]
    public void DropAccountRoutesTruncatesAndFallsBackFromLibrary()
    {
        NavigationModel model = new();
        model.Push(new Route.Album("a"));
        model.Push(new Route.Playlist(Route.LikedMusicBrowseId));
        model.Push(new Route.Artist("b"));
        model.Select(SidebarSection.Library);
        model.Push(new Route.Library(null));
        model.DropAccountRoutes();
        Assert.Equal<Route>([new Route.Album("a")], model.PathFor(SidebarSection.Home));
        Assert.Empty(model.PathFor(SidebarSection.Library));
        Assert.Equal(SidebarSection.Home, model.Selection);
    }

    [Fact]
    public void DropAccountRoutesLeavesPodcasts()
    {
        NavigationModel model = new();
        model.Select(SidebarSection.Podcasts);
        model.Push(new Route.Podcast("MPSPPLa"));
        model.DropAccountRoutes();
        Assert.Empty(model.PathFor(SidebarSection.Podcasts));
        Assert.Equal(SidebarSection.Home, model.Selection);
    }

    [Fact]
    public void GuestStartingPagePodcastsOpensHome()
    {
        NavigationModel model = NavigationModel.Restored(null, isSignedIn: false, startingPage: SidebarSection.Podcasts);
        Assert.Equal(SidebarSection.Home, model.Selection);
    }

    [Fact]
    public void DropAccountRoutesFiltersForward()
    {
        NavigationModel model = new();
        model.Push(new Route.History());
        model.Back();
        model.DropAccountRoutes();
        Assert.False(model.CanGoForward);
    }

    [Fact]
    public void EveryPlaylistIsAccountOnly()
    {
        Assert.True(new Route.Playlist("VLPL123").RequiresAccount);
        Assert.True(new Route.History().RequiresAccount);
        Assert.True(new Route.More("FEmusic_x", null).RequiresAccount);
    }

    [Fact]
    public void DropAccountRoutesClearsLibraryPlaylists()
    {
        NavigationModel model = new();
        model.Select(SidebarSection.Library);
        model.Push(new Route.Playlist("VLPLx"));
        model.Push(new Route.Album("a"));
        model.Back();
        model.DropAccountRoutes();
        model.Select(SidebarSection.Library);
        Assert.Empty(model.PathFor(SidebarSection.Library));
        Assert.False(model.CanGoForward);
    }

    [Fact]
    public void ReplaceLastSwapsTheTopAndClearsForward()
    {
        NavigationModel model = new();
        model.Push(new Route.Album("a"));
        model.Push(new Route.Search("q", null));
        model.ReplaceLast(new Route.Search("q", "p"));
        Assert.Equal<Route>([new Route.Album("a"), new Route.Search("q", "p")], model.PathFor(SidebarSection.Home));
        model.Back();
        model.ReplaceLast(new Route.Artist("b"));
        Assert.False(model.CanGoForward);
        Assert.Equal<Route>([new Route.Artist("b")], model.PathFor(SidebarSection.Home));
    }

    [Fact]
    public void ReplaceLastPushesOnAnEmptyStack()
    {
        NavigationModel model = new();
        model.ReplaceLast(new Route.History());
        Assert.Equal<Route>([new Route.History()], model.PathFor(SidebarSection.Home));
    }

    [Fact]
    public void DropIdentityRoutesTruncatesAtTheFirstAccountRouteAndClearsForward()
    {
        NavigationModel model = new();
        model.Push(new Route.Explore(new ExploreRoute.Charts()));
        model.Push(new Route.Search("q", null));
        model.Push(new Route.Album("a"));
        model.Push(new Route.Search("r", null));
        model.Back();
        model.DropIdentityRoutes();
        Assert.Equal<Route>([new Route.Explore(new ExploreRoute.Charts())], model.PathFor(SidebarSection.Home));
        Assert.False(model.CanGoForward);
    }

    [Fact]
    public void DropIdentityRoutesCutsForwardAtTheFirstAccountRoute()
    {
        NavigationModel model = new();
        model.Push(new Route.Explore(new ExploreRoute.Charts()));
        model.Push(new Route.Search("q", null));
        model.Push(new Route.Album("a"));
        model.Back();
        model.Back();
        model.DropIdentityRoutes();
        Assert.Equal<Route>([new Route.Explore(new ExploreRoute.Charts())], model.PathFor(SidebarSection.Home));
        Assert.False(model.CanGoForward);
    }

    [Fact]
    public void SignOutDropsSearchRoutes()
    {
        NavigationModel model = new();
        model.Push(new Route.Search("q", null));
        model.DropAccountRoutes();
        Assert.Empty(model.PathFor(SidebarSection.Home));
    }

    [Fact]
    public void RequestingANewPlaylistCountsEveryRequest()
    {
        NavigationModel model = new();
        Assert.Equal(0, model.NewPlaylistRequests);
        model.RequestNewPlaylist();
        model.RequestNewPlaylist();
        Assert.Equal(2, model.NewPlaylistRequests);
    }

    [Fact]
    public void NewPlaylistRequestCarriesTheSongsAndResets()
    {
        NavigationModel model = new();
        model.RequestNewPlaylist([VideoId.Create("a"), VideoId.Create("b")]);
        Assert.Equal<VideoId>([VideoId.Create("a"), VideoId.Create("b")], model.PendingPlaylistVideoIds);
        Assert.Equal(1, model.NewPlaylistRequests);
        model.RequestNewPlaylist();
        Assert.Empty(model.PendingPlaylistVideoIds);
    }

    [Fact]
    public void PushAndReplaceLastClosePlayerPage()
    {
        NavigationModel model = new();
        model.IsPlayerPagePresented = true;
        model.Push(new Route.History());
        Assert.False(model.IsPlayerPagePresented);
        model.IsPlayerPagePresented = true;
        model.ReplaceLast(new Route.History());
        Assert.False(model.IsPlayerPagePresented);
    }

    [Fact]
    public void SidebarAndTopBarNavigationClosePlayerPage()
    {
        NavigationModel model = new();
        model.Push(new Route.History());
        model.IsPlayerPagePresented = true;
        model.Back();
        Assert.False(model.IsPlayerPagePresented);
        Assert.Equal<Route>([new Route.History()], model.PathFor(model.Selection));

        model.IsPlayerPagePresented = true;
        model.Select(SidebarSection.Library);
        Assert.False(model.IsPlayerPagePresented);
        Assert.Equal(SidebarSection.Library, model.Selection);

        model.IsPlayerPagePresented = true;
        model.Forward();
        Assert.False(model.IsPlayerPagePresented);
    }

    [Fact]
    public void BackFromPodcastsReturnsToHistoryAndANewVisitClearsForward()
    {
        NavigationModel model = new();
        model.Select(SidebarSection.Library);
        model.Push(new Route.History());
        model.Select(SidebarSection.Podcasts);
        model.Back();
        Assert.Equal(SidebarSection.Library, model.Selection);
        Assert.Equal<Route>([new Route.History()], model.PathFor(SidebarSection.Library));
        model.Forward();
        Assert.Equal(SidebarSection.Podcasts, model.Selection);
        model.Back();
        model.Select(SidebarSection.Explore);
        Assert.False(model.CanGoForward);
    }

    [Theory]
    [MemberData(nameof(AllSections))]
    public void SearchFromAnySectionCanBeLeftAndReturnedTo(SidebarSection section)
    {
        NavigationModel model = new();
        model.Select(section);
        Route search = new Route.Search("q", null);
        model.Push(search);
        Assert.True(model.IsShowingSearch);
        SidebarSection other = section == SidebarSection.Explore ? SidebarSection.Home : SidebarSection.Explore;
        model.Select(other);
        Assert.False(model.IsShowingSearch);
        model.Back();
        Assert.True(model.Selection == section && model.IsShowingSearch);
        model.Back();
        Assert.True(model.Selection == section && !model.IsShowingSearch);
        Assert.Empty(model.PathFor(section));
    }

    [Fact]
    public void APageOpenedFromSearchStillHighlightsNoSidebarRow()
    {
        NavigationModel model = new();
        model.Push(new Route.Search("q", null));
        model.Push(new Route.Album("a"));
        Assert.True(model.IsShowingSearch);
    }

    [Fact]
    public void SigningOutLeavesNoBackStepThatShowsTheSameScreen()
    {
        NavigationModel model = new();
        model.Select(SidebarSection.Explore);
        model.Select(SidebarSection.Library);
        model.Select(SidebarSection.Explore);
        model.Select(SidebarSection.Home);
        model.DropAccountRoutes();
        model.Back();
        Assert.Equal(SidebarSection.Explore, model.Selection);
        model.Back();
        Assert.Equal(SidebarSection.Home, model.Selection);
    }

    [Fact]
    public void ASnapshotWithSeveralStacksFromTheOldFormatRestores()
    {
        const string json = """{"version":1,"section":{"library":{}},"isSignedIn":true,"paths":[{"library":{}},[{"playlist":{"browseId":"VLp"}}],{"home":{}},[{"album":{"browseId":"a"}}]]}""";
        NavigationModel model = NavigationModel.Restored(Encoding.UTF8.GetBytes(json), isSignedIn: true, isLaunch: false);
        Assert.Equal(SidebarSection.Library, model.Selection);
        Assert.Equal<Route>([new Route.Playlist("VLp")], model.PathFor(SidebarSection.Library));
        Assert.Equal<Route>([new Route.Album("a")], model.PathFor(SidebarSection.Home));
        Assert.False(model.CanGoForward);
    }

    [Fact]
    public void SystemPopOnARestoredStackFeedsForward()
    {
        byte[] data = NavigationSnapshots.Saved(saved =>
        {
            saved.Push(new Route.Explore(new ExploreRoute.Charts()));
            saved.Push(new Route.Album("a"));
        });
        NavigationModel model = NavigationModel.Restored(data, isSignedIn: true);
        model.SetPath([new Route.Explore(new ExploreRoute.Charts())], SidebarSection.Home);
        Assert.True(model.CanGoForward);
        model.Back();
        Assert.Empty(model.PathFor(SidebarSection.Home));
    }

    [Fact]
    public void RestoreRoundTripsSectionAndStacks()
    {
        byte[] data = NavigationSnapshots.Saved(saved =>
        {
            saved.Push(new Route.Explore(new ExploreRoute.Charts()));
            saved.Push(new Route.Album("a"));
            saved.Select(SidebarSection.Library);
            saved.Push(new Route.Playlist("p"));
        });
        NavigationModel model = NavigationModel.Restored(data, isSignedIn: true);
        Assert.Equal(SidebarSection.Library, model.Selection);
        Assert.Equal<Route>([new Route.Playlist("p")], model.PathFor(SidebarSection.Library));
        Assert.Empty(model.PathFor(SidebarSection.Home));
        Assert.False(model.CanGoForward);
        model.Back();
        Assert.Empty(model.PathFor(SidebarSection.Library));
    }

    [Fact]
    public void RelaunchRestoresOnlyTheActiveSection()
    {
        byte[] data = NavigationSnapshots.Saved(saved =>
        {
            saved.Push(new Route.Album("a"));
            saved.Select(SidebarSection.Explore);
            saved.Push(new Route.Explore(new ExploreRoute.Charts()));
        });
        NavigationModel model = NavigationModel.Restored(data, isSignedIn: true);
        Assert.Equal(SidebarSection.Explore, model.Selection);
        Assert.Equal<Route>([new Route.Explore(new ExploreRoute.Charts())], model.PathFor(SidebarSection.Explore));
        Assert.Empty(model.PathFor(SidebarSection.Home));
    }

    [Fact]
    public void ReopenKeepsEveryStack()
    {
        byte[] data = NavigationSnapshots.Saved(saved =>
        {
            saved.Push(new Route.Album("a"));
            saved.Select(SidebarSection.Explore);
            saved.Push(new Route.Explore(new ExploreRoute.Charts()));
        });
        NavigationModel model = NavigationModel.Restored(data, isSignedIn: true, startingPage: null, isLaunch: false);
        Assert.Equal(SidebarSection.Explore, model.Selection);
        Assert.Equal<Route>([new Route.Album("a")], model.PathFor(SidebarSection.Home));
        Assert.Equal<Route>([new Route.Explore(new ExploreRoute.Charts())], model.PathFor(SidebarSection.Explore));
    }

    [Fact]
    public void BackAfterRestoreWalksTheStack()
    {
        byte[] data = NavigationSnapshots.Saved(saved =>
        {
            saved.Push(new Route.Explore(new ExploreRoute.Charts()));
            saved.Push(new Route.Album("a"));
        });
        NavigationModel model = NavigationModel.Restored(data, isSignedIn: true);
        model.Back();
        Assert.Equal<Route>([new Route.Explore(new ExploreRoute.Charts())], model.PathFor(SidebarSection.Home));
        model.Back();
        Assert.Empty(model.PathFor(SidebarSection.Home));
    }

    [Fact]
    public void SignedInSnapshotRestoredAsGuestDropsAccountRoutes()
    {
        byte[] data = NavigationSnapshots.Saved(saved =>
        {
            saved.Push(new Route.Album("a"));
            saved.Push(new Route.Playlist("p"));
            saved.Select(SidebarSection.Library);
            saved.Push(new Route.History());
        });
        NavigationModel model = NavigationModel.Restored(data, isSignedIn: false);
        Assert.Equal(SidebarSection.Home, model.Selection);
        Assert.Empty(model.PathFor(SidebarSection.Library));
        Assert.Empty(model.PathFor(SidebarSection.Home));
    }

    [Fact]
    public void ReopenWhileSignedOutDropsAccountRoutes()
    {
        byte[] data = NavigationSnapshots.Saved(saved =>
        {
            saved.Push(new Route.Album("a"));
            saved.Push(new Route.Playlist("p"));
            saved.Select(SidebarSection.Library);
            saved.Push(new Route.History());
        });
        NavigationModel model = NavigationModel.Restored(data, isSignedIn: false, startingPage: null, isLaunch: false);
        Assert.Equal(SidebarSection.Home, model.Selection);
        Assert.Equal<Route>([new Route.Album("a")], model.PathFor(SidebarSection.Home));
        Assert.Empty(model.PathFor(SidebarSection.Library));
    }

    [Fact]
    public void GuestSnapshotRestoredSignedInDropsIdentityRoutes()
    {
        byte[] data = NavigationSnapshots.Saved(saved =>
        {
            saved.Push(new Route.Album("a"));
            saved.Push(new Route.Search("q", null));
        }, signedIn: false);
        NavigationModel model = NavigationModel.Restored(data, isSignedIn: true);
        Assert.Equal<Route>([new Route.Album("a")], model.PathFor(SidebarSection.Home));
    }

    [Fact]
    public void SnapshotSavedWithLegacyAccountIndexStillRestores()
    {
        const string json = """{"version":1,"section":{"home":{}},"isSignedIn":true,"authUserIndex":1,"paths":[{"home":{}},[{"history":{}}]]}""";
        NavigationModel model = NavigationModel.Restored(Encoding.UTF8.GetBytes(json), isSignedIn: true);
        Assert.Equal(SidebarSection.Home, model.Selection);
        Assert.Equal<Route>([new Route.History()], model.PathFor(SidebarSection.Home));
    }

    [Fact]
    public void UnreadableVersionedOrDeepSnapshotsStartAtHome()
    {
        EquatableList<Route> tooDeep = [.. Enumerable.Repeat(new Route.History(), NavigationModel.MaxRestoredDepth + 1)];
        NavigationSnapshot deep = new(
            SidebarSection.Explore, new Dictionary<SidebarSection, EquatableList<Route>> { [SidebarSection.Explore] = tooDeep }, IsSignedIn: true);
        NavigationSnapshot future = new(
            SidebarSection.Explore, new Dictionary<SidebarSection, EquatableList<Route>>(), IsSignedIn: true, Version: 2);
        byte[]?[] unusable = ["junk"u8.ToArray(), deep.ToJson(), future.ToJson(), null];
        foreach (byte[]? data in unusable)
        {
            NavigationModel model = NavigationModel.Restored(data, isSignedIn: true);
            Assert.Equal(SidebarSection.Home, model.Selection);
            Assert.Empty(model.PathFor(SidebarSection.Explore));
        }
    }
}
