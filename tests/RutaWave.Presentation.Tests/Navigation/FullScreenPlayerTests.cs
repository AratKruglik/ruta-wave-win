using RutaWave.Presentation.Navigation;
using Xunit;

namespace RutaWave.Presentation.Tests.Navigation;

public sealed class FullScreenPlayerTests
{
    [Fact]
    public void EnterOpensThePageAndLeaveClosesItAgain()
    {
        NavigationModel model = new();
        model.ToggleFullScreenPlayer();
        Assert.True(model.IsFullScreenPlayer);
        Assert.True(model.IsPlayerPagePresented);
        model.ToggleFullScreenPlayer();
        Assert.False(model.IsFullScreenPlayer);
        Assert.False(model.IsPlayerPagePresented);
        Assert.Equal(2, model.FullScreenRequests);
    }

    [Fact]
    public void LeaveRestoresTheOpenTab()
    {
        NavigationModel model = new();
        model.TogglePlayerPage(PlayerPageTab.Lyrics);
        model.ToggleFullScreenPlayer();
        model.PlayerPageTab = PlayerPageTab.UpNext;
        model.LeaveFullScreenPlayer();
        Assert.True(model.IsPlayerPagePresented);
        Assert.Equal(PlayerPageTab.Lyrics, model.PlayerPageTab);
        Assert.False(model.IsFullScreenPlayer);
    }

    [Fact]
    public void ClosingThePageEndsTheModeWithoutARequestOrRestore()
    {
        NavigationModel model = new();
        model.TogglePlayerPage(PlayerPageTab.Lyrics);
        model.ToggleFullScreenPlayer();
        model.PlayerPageTab = PlayerPageTab.Related;
        model.IsPlayerPagePresented = false;
        Assert.False(model.IsFullScreenPlayer);
        Assert.Equal(PlayerPageTab.Related, model.PlayerPageTab);
        Assert.Equal(1, model.FullScreenRequests);
    }

    [Fact]
    public void OtherNavigationEndsTheMode()
    {
        Action<NavigationModel>[] actions =
        [
            model => model.Select(SidebarSection.Library), model => model.Push(new Route.Playlist("VLPL1")), model => model.Back(),
            model => model.ShowCurrentTrack(null), model => model.RequestFind(),
        ];
        foreach (Action<NavigationModel> action in actions)
        {
            NavigationModel model = new();
            model.ToggleFullScreenPlayer();
            action(model);
            Assert.False(model.IsFullScreenPlayer);
        }
    }

    [Fact]
    public void LeaveIsIdempotentAndANoOpWhileOff()
    {
        NavigationModel model = new();
        model.LeaveFullScreenPlayer();
        Assert.Equal(0, model.FullScreenRequests);
        model.ToggleFullScreenPlayer();
        model.LeaveFullScreenPlayer();
        model.LeaveFullScreenPlayer();
        Assert.Equal(2, model.FullScreenRequests);
    }

    [Fact]
    public void SwitchingTabsKeepsTheMode()
    {
        NavigationModel model = new();
        model.ToggleFullScreenPlayer();
        model.TogglePlayerPage(PlayerPageTab.Lyrics);
        Assert.True(model.IsFullScreenPlayer);
    }

    [Fact]
    public void ANewModeRecordsTheCurrentState()
    {
        NavigationModel model = new();
        model.ToggleFullScreenPlayer();
        model.IsPlayerPagePresented = false;
        model.TogglePlayerPage(PlayerPageTab.Related);
        model.ToggleFullScreenPlayer();
        model.LeaveFullScreenPlayer();
        Assert.True(model.IsPlayerPagePresented);
        Assert.Equal(PlayerPageTab.Related, model.PlayerPageTab);
    }

    [Fact]
    public void EnteringAndLeavingKeepsTheNavigationState()
    {
        NavigationModel model = new();
        model.Select(SidebarSection.Library);
        model.Push(new Route.Playlist("VLPL1"));
        model.Back();
        model.ToggleFullScreenPlayer();
        model.LeaveFullScreenPlayer();
        Assert.Equal(SidebarSection.Library, model.Selection);
        Assert.Empty(model.PathFor(SidebarSection.Library));
        Assert.True(model.CanGoForward);
    }
}
