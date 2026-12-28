using RutaWave.Music.SharedKernel;
using Xunit;

namespace RutaWave.PlayerEngine.Tests;

public class NavigationTrackerTests
{
    private static readonly Uri First = new("https://music.youtube.com/watch?v=aaa");
    private static readonly Uri Second = new("https://music.youtube.com/watch?v=bbb");

    [Fact]
    public void RequestedNavigationCarriesItsToken()
    {
        NavigationTracker tracker = new();
        object token = tracker.Request(First);

        Assert.True(tracker.Started(1, First));
        Assert.Same(token, tracker.TokenOf(1));
    }

    [Fact]
    public void SupersededNavigationHasNoToken()
    {
        NavigationTracker tracker = new();
        tracker.Request(First);
        tracker.Started(1, First);
        object token = tracker.Request(Second);

        Assert.Null(tracker.TokenOf(1));
        Assert.True(tracker.Started(2, Second));
        Assert.Same(token, tracker.TokenOf(2));
    }

    [Fact]
    public void LastStartWinsForTwoRequestsOfOneUrl()
    {
        NavigationTracker tracker = new();
        tracker.Request(First);
        object token = tracker.Request(First);
        tracker.Started(1, First);
        tracker.Started(2, First);

        Assert.Null(tracker.TokenOf(1));
        Assert.Same(token, tracker.TokenOf(2));
    }

    [Fact]
    public void PageInitiatedNavigationHasNoToken()
    {
        NavigationTracker tracker = new();
        object token = tracker.Request(First);
        tracker.Started(1, First);

        Assert.False(tracker.Started(2, Second));
        Assert.False(tracker.Started(3, null));
        Assert.Null(tracker.TokenOf(2));
        Assert.Null(tracker.TokenOf(3));
        Assert.Same(token, tracker.TokenOf(1));
    }

    [Fact]
    public void OtherNavigationDoesNotFinishTheRequestedOneStillLoading()
    {
        NavigationTracker tracker = new();
        tracker.Request(First);
        tracker.Started(1, First);

        Assert.False(tracker.Finished(2));
        Assert.True(tracker.Finished(1));
        Assert.True(tracker.Finished(3));
    }

    [Fact]
    public void ChannelLoadUrlMatchesTheStartedNavigation()
    {
        Uri url = PlayerRules.LoadUrl(VideoId.Create("dQw4w9WgXcQ"), null, signedIn: true, pageId: "123")!;
        NavigationTracker tracker = new();
        object token = tracker.Request(url);

        Assert.True(tracker.Started(1, new Uri(url.AbsoluteUri)));
        Assert.Same(token, tracker.TokenOf(1));
    }
}
