using RutaWave.AppSettings;
using RutaWave.Presentation.Navigation;
using Xunit;

namespace RutaWave.Presentation.Tests.Navigation;

public sealed class StartingPageTests
{
    public static TheoryData<SidebarSection> AllSections => [.. Enum.GetValues<SidebarSection>()];

    [Fact]
    public void StartingPageOpensAtTheRootOfItsSection()
    {
        byte[] data = NavigationSnapshots.Saved(saved =>
        {
            saved.Push(new Route.Album("a"));
            saved.Select(SidebarSection.Explore);
            saved.Push(new Route.Explore(new ExploreRoute.Charts()));
        });
        NavigationModel model = NavigationModel.Restored(data, isSignedIn: true, startingPage: SidebarSection.Home);
        Assert.Equal(SidebarSection.Home, model.Selection);
        Assert.Empty(model.PathFor(SidebarSection.Home));
        Assert.Empty(model.PathFor(SidebarSection.Explore));
    }

    [Fact]
    public void StartingPageOnReopenKeepsOtherStacks()
    {
        byte[] data = NavigationSnapshots.Saved(saved =>
        {
            saved.Select(SidebarSection.Explore);
            saved.Push(new Route.Explore(new ExploreRoute.Charts()));
        });
        NavigationModel model = NavigationModel.Restored(data, isSignedIn: true, startingPage: SidebarSection.Home, isLaunch: false);
        Assert.Equal(SidebarSection.Home, model.Selection);
        Assert.Equal<Route>([new Route.Explore(new ExploreRoute.Charts())], model.PathFor(SidebarSection.Explore));
    }

    [Fact]
    public void NoStartingPageReopensTheLastSection()
    {
        byte[] data = NavigationSnapshots.Saved(saved =>
        {
            saved.Select(SidebarSection.Explore);
            saved.Push(new Route.Explore(new ExploreRoute.Charts()));
        });
        NavigationModel model = NavigationModel.Restored(data, isSignedIn: true, startingPage: null);
        Assert.Equal(SidebarSection.Explore, model.Selection);
        Assert.Equal<Route>([new Route.Explore(new ExploreRoute.Charts())], model.PathFor(SidebarSection.Explore));
    }

    [Fact]
    public void StartingPageAppliesWithoutASnapshot()
    {
        NavigationModel model = NavigationModel.Restored(null, isSignedIn: true, startingPage: SidebarSection.Library);
        Assert.Equal(SidebarSection.Library, model.Selection);
    }

    [Fact]
    public void GuestStartingOnLibraryOpensHome()
    {
        NavigationModel model = NavigationModel.Restored(null, isSignedIn: false, startingPage: SidebarSection.Library);
        Assert.Equal(SidebarSection.Home, model.Selection);
    }

    [Theory]
    [MemberData(nameof(AllSections))]
    public void SectionPreferenceRoundTrips(SidebarSection section)
    {
        Assert.Equal(section, SidebarSections.FromPreference(section.Preference()));
    }

    [Fact]
    public void PreferenceValuesMatchTheSettingsStore()
    {
        Assert.Equal(Preferences.StartingPages, Enum.GetValues<SidebarSection>().Select(s => s.Preference()));
    }

    [Fact]
    public void UnknownStartingPageIsNil()
    {
        Assert.Null(SidebarSections.FromPreference("last"));
        Assert.Null(SidebarSections.FromPreference(null));
    }

    [Fact]
    public void FindFocusesTheFilterWhenThePageHasOneAndSearchOtherwise()
    {
        NavigationModel model = new();
        model.RequestFind();
        Assert.Equal(1, model.SearchFocusRequests);
        Assert.Equal(0, model.FilterFocusRequests);

        model.SetFilter(Guid.NewGuid());
        model.IsPlayerPagePresented = true;
        model.RequestFind();
        Assert.Equal(1, model.FilterFocusRequests);
        Assert.Equal(1, model.SearchFocusRequests);
        Assert.False(model.IsPlayerPagePresented);
    }

    [Fact]
    public void AStaleFilterOwnerDoesNotClearTheCurrentOne()
    {
        NavigationModel model = new();
        Guid old = Guid.NewGuid();
        Guid current = Guid.NewGuid();
        model.SetFilter(old);
        model.SetFilter(current);
        model.ClearFilter(old);
        Assert.Equal(current, model.FilterOwner);
        model.ClearFilter(current);
        Assert.False(model.HasPageFilter);
    }

    [Fact]
    public void EditingTextCoversSearchAndFilter()
    {
        NavigationModel model = new();
        Assert.False(model.IsEditingText);
        model.IsFilterFocused = true;
        Assert.True(model.IsEditingText);
        model.IsFilterFocused = false;
        model.IsSearchFocused = true;
        Assert.True(model.IsEditingText);
    }
}
