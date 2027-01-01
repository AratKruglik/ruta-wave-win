using System.Text;
using RutaWave.AppSettings;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Navigation;
using Xunit;

namespace RutaWave.Presentation.Tests.Navigation;

public sealed class NavigationSnapshotTests
{
    private static NavigationModel Reopened(byte[]? data) => NavigationModel.Restored(data, isSignedIn: true, isLaunch: false);

    [Fact]
    public void EveryRouteRoundTrips()
    {
        Route[] routes =
        [
            new Route.Explore(new ExploreRoute.NewReleases()), new Route.Explore(new ExploreRoute.Charts()),
            new Route.Explore(new ExploreRoute.Moods()), new Route.Explore(new ExploreRoute.Mood("p")),
            new Route.Library(null), new Route.Library("songs"),
            new Route.Search("пісня \"🎵\"", null), new Route.Search("q", "songs"),
            new Route.Album("a"), new Route.Album("a", "p"), new Route.Artist("b"), new Route.Playlist("c"),
            new Route.Podcast("d"), new Route.More("e", null), new Route.More("e", "p"), new Route.History(),
        ];
        byte[] data = NavigationSnapshots.Saved(saved =>
        {
            foreach (Route route in routes)
            {
                saved.Push(route);
            }

            saved.Select(SidebarSection.Podcasts);
            saved.Push(new Route.Podcast("d"));
        });
        NavigationModel model = Reopened(data);
        Assert.Equal(SidebarSection.Podcasts, model.Selection);
        Assert.Equal(routes, model.PathFor(SidebarSection.Home));
        Assert.Equal<Route>([new Route.Podcast("d")], model.PathFor(SidebarSection.Podcasts));
    }

    [Fact]
    public void TheSameStateAlwaysSerialisesTheSame()
    {
        byte[] homeFirst = NavigationSnapshots.Saved(saved =>
        {
            saved.Push(new Route.Album("a"));
            saved.Select(SidebarSection.Explore);
            saved.Push(new Route.Album("b"));
        });
        byte[] exploreFirst = NavigationSnapshots.Saved(saved =>
        {
            saved.Select(SidebarSection.Explore);
            saved.Push(new Route.Album("b"));
            saved.Select(SidebarSection.Home);
            saved.Push(new Route.Album("a"));
            saved.Select(SidebarSection.Explore);
        });
        Assert.Equal(homeFirst, exploreFirst);
    }

    [Fact]
    public void AnOversizedSnapshotIsIgnored()
    {
        byte[] Padded(int size)
        {
            byte[] data = [.. NavigationSnapshots.Saved(saved => saved.Select(SidebarSection.Explore))];
            return [.. data, .. Enumerable.Repeat((byte)' ', size - data.Length)];
        }

        Assert.Equal(SidebarSection.Explore, Reopened(Padded(Preferences.MaxNavigationStateBytes)).Selection);
        Assert.Equal(SidebarSection.Home, Reopened(Padded(Preferences.MaxNavigationStateBytes + 1)).Selection);
    }

    public static TheoryData<string> Malformed =>
    [
        "",
        "null",
        "[]",
        "1",
        "{}",
        """{"version":1,"section":{"explore":{}},"isSignedIn":true""",
        """{"version":1,"section":{"explore":{}},"isSignedIn":true}""",
        """{"version":1,"section":{"explore":{}},"paths":[]}""",
        """{"version":"1","section":{"explore":{}},"isSignedIn":true,"paths":[]}""",
        """{"version":1.5,"section":{"explore":{}},"isSignedIn":true,"paths":[]}""",
        """{"version":99999999999,"section":{"explore":{}},"isSignedIn":true,"paths":[]}""",
        """{"version":1,"section":{"explore":{}},"isSignedIn":1,"paths":[]}""",
        """{"version":1,"section":{"attic":{}},"isSignedIn":true,"paths":[]}""",
        """{"version":1,"section":{},"isSignedIn":true,"paths":[]}""",
        """{"version":1,"section":"explore","isSignedIn":true,"paths":[]}""",
        """{"version":1,"section":{"explore":{}},"isSignedIn":true,"paths":{}}""",
        """{"version":1,"section":{"explore":{}},"isSignedIn":true,"paths":[{"home":{}}]}""",
        """{"version":1,"section":{"explore":{}},"isSignedIn":true,"paths":[{"home":{}},{}]}""",
        """{"version":1,"section":{"explore":{}},"isSignedIn":true,"paths":[{"home":{}},[{"attic":{}}]]}""",
        """{"version":1,"section":{"explore":{}},"isSignedIn":true,"paths":[{"home":{}},[{"album":{}}]]}""",
        """{"version":1,"section":{"explore":{}},"isSignedIn":true,"paths":[{"home":{}},[{"album":{"browseId":1}}]]}""",
        """{"version":1,"section":{"explore":{}},"isSignedIn":true,"paths":[{"home":{}},[{"album":{"browseId":null}}]]}""",
        """{"version":1,"section":{"explore":{}},"isSignedIn":true,"paths":[{"home":{}},[{"album":[]}]]}""",
        """{"version":1,"section":{"explore":{}},"isSignedIn":true,"paths":[{"home":{}},[{"album":{"browseId":"\ud800"}}]]}""",
        """{"version":1,"section":{"explore":{}},"isSignedIn":true,"paths":[{"home":{}},[{"explore":{}}]]}""",
        """{"version":1,"section":{"explore":{}},"isSignedIn":true,"paths":[{"home":{}},[{"explore":{"_0":{"mood":{}}}}]]}""",
    ];

    [Theory]
    [MemberData(nameof(Malformed))]
    public void AMalformedSnapshotStartsAtHomeWithoutThrowing(string json)
    {
        NavigationModel model = Reopened(Encoding.UTF8.GetBytes(json));
        Assert.Equal(SidebarSection.Home, model.Selection);
        Assert.Empty(model.PathFor(SidebarSection.Home));
    }

    [Fact]
    public void InvalidUtf8AndDeepNestingAreIgnored()
    {
        byte[] invalid = [.. """{"version":1,"section":{"explore":{}},"isSignedIn":true,"paths":[{"home":{}},[{"album":{"browseId":" """u8, 0xFF, .. "\"}}]]}"u8];
        Assert.Equal(SidebarSection.Home, Reopened(invalid).Selection);
        Assert.Equal(SidebarSection.Home, Reopened(Encoding.UTF8.GetBytes(new string('[', 10_000))).Selection);
    }

    [Fact]
    public void AStackAtTheDepthLimitIsRestored()
    {
        EquatableList<Route> path = [.. Enumerable.Repeat(new Route.Album("a"), NavigationModel.MaxRestoredDepth)];
        NavigationSnapshot snapshot = new(
            SidebarSection.Explore, new Dictionary<SidebarSection, EquatableList<Route>> { [SidebarSection.Explore] = path }, IsSignedIn: true);
        Assert.Equal(NavigationModel.MaxRestoredDepth, Reopened(snapshot.ToJson()).PathFor(SidebarSection.Explore).Count);
    }
}
