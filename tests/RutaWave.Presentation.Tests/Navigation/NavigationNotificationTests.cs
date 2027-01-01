using RutaWave.Presentation.Navigation;
using Xunit;

namespace RutaWave.Presentation.Tests.Navigation;

/// <summary>Windows only: what SwiftUI observation gives the macOS views, the WinUI frames get from <c>PropertyChanged</c>.</summary>
public sealed class NavigationNotificationTests
{
    private static List<string> Names(NavigationModel model, Action<NavigationModel> action)
    {
        List<string> names = [];
        model.PropertyChanged += (_, e) => names.Add(e.PropertyName!);
        action(model);
        return names;
    }

    [Fact]
    public void APushAnnouncesThePathAndBackOnce()
    {
        List<string> names = Names(new NavigationModel(), m => m.Push(new Route.Album("a")));
        Assert.Equal([nameof(NavigationModel.Paths), nameof(NavigationModel.CanGoBack)], names);
    }

    [Fact]
    public void ListenersNeverSeeAHalfDoneStep()
    {
        NavigationModel model = new();
        model.Push(new Route.Album("a"));
        model.Select(SidebarSection.Explore);
        List<(SidebarSection, int, bool)> seen = [];
        model.PropertyChanged += (_, _) => seen.Add((model.Selection, model.PathFor(model.Selection).Count, model.CanGoForward));
        model.Back();
        Assert.NotEmpty(seen);
        Assert.All(seen, state => Assert.Equal((SidebarSection.Home, 1, true), state));
    }

    [Fact]
    public void AStepThatChangesNothingIsSilent()
    {
        NavigationModel model = new();
        Assert.Empty(Names(model, m =>
        {
            m.Back();
            m.Forward();
            m.SetPath([], SidebarSection.Home);
            m.LeaveFullScreenPlayer();
            m.IsPlayerPagePresented = false;
        }));
    }

    [Fact]
    public void ThePlayerPageStaysOpenWithoutFlickerWhenShowCurrentTrackReopensIt()
    {
        NavigationModel model = new();
        model.TogglePlayerPage(PlayerPageTab.Lyrics);
        Assert.Equal([nameof(NavigationModel.PlayerPageTab)], Names(model, m => m.ShowCurrentTrack(null)));
    }

    [Fact]
    public void AListenerMayNavigateAgain()
    {
        NavigationModel model = new();
        model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(NavigationModel.Selection) && model.Selection == SidebarSection.Library)
            {
                model.Select(SidebarSection.Explore);
            }
        };
        model.Select(SidebarSection.Library);
        Assert.Equal(SidebarSection.Explore, model.Selection);
    }

    [Fact]
    public void EveryRequestAndDerivedStateIsAnnounced()
    {
        NavigationModel model = new();
        List<string> names = Names(model, m =>
        {
            m.Select(SidebarSection.Home);
            m.RequestNewPlaylist();
            m.RequestSearchFocus();
            m.IsSearchFocused = true;
            m.SetFilter(Guid.NewGuid());
            m.RequestFind();
            m.ToggleFullScreenPlayer();
            m.Push(new Route.Search("q", null));
            m.Back();
        });
        string[] expected =
        [
            nameof(NavigationModel.ScrollToTopRequests), nameof(NavigationModel.NewPlaylistRequests),
            nameof(NavigationModel.SearchFocusRequests), nameof(NavigationModel.IsSearchFocused), nameof(NavigationModel.IsEditingText),
            nameof(NavigationModel.HasPageFilter), nameof(NavigationModel.FilterFocusRequests),
            nameof(NavigationModel.IsFullScreenPlayer), nameof(NavigationModel.FullScreenRequests),
            nameof(NavigationModel.IsPlayerPagePresented), nameof(NavigationModel.IsShowingSearch), nameof(NavigationModel.CanGoForward),
        ];
        Assert.Empty(expected.Except(names));
    }
}
