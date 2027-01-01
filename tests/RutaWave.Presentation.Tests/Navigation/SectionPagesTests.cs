using RutaWave.Presentation.Navigation;
using Xunit;

namespace RutaWave.Presentation.Tests.Navigation;

public sealed class SectionPagesTests
{
    private static readonly Route Album = new Route.Album("MPREb_1");
    private static readonly Route Artist = new Route.Artist("UC1");
    private static readonly Route Playlist = new Route.Playlist("VLPL1");

    private readonly SectionPages<Page> _stack = new(route => new Page(route));

    [Fact]
    public void TheFirstPageComesInPlace()
    {
        (Page page, PageTransition transition) = _stack.Show([Album]);
        Assert.Equal(Album, page.Route);
        Assert.Equal(PageTransition.None, transition);
    }

    [Fact]
    public void APushSlidesInAndBackReturnsTheSamePage()
    {
        Page root = _stack.Show([]).Page;
        Page album = _stack.Show([Album]).Page;
        (Page artist, PageTransition push) = _stack.Show([Album, Artist]);
        Assert.Equal((Artist, PageTransition.Push), (artist.Route, push));

        Assert.Equal((album, PageTransition.Pop), _stack.Show([Album]));
        Assert.Equal((root, PageTransition.Pop), _stack.Show([]));
    }

    [Fact]
    public void AnUnchangedPathKeepsThePage()
    {
        Page album = _stack.Show([Album]).Page;
        Assert.Equal((album, PageTransition.None), _stack.Show([Album]));
    }

    [Fact]
    public void APageLeftByBackIsBuiltAgain()
    {
        _stack.Show([]);
        Page album = _stack.Show([Album]).Page;
        _stack.Show([]);
        Assert.NotSame(album, _stack.Show([Album]).Page);
    }

    [Fact]
    public void AReplacedPageComesInPlace()
    {
        Page album = _stack.Show([Album]).Page;
        Assert.Equal(PageTransition.None, _stack.Show([Album]).Transition);
        _stack.Show([Album, Artist]);
        (Page playlist, PageTransition transition) = _stack.Show([Album, Playlist]);
        Assert.Equal((Playlist, PageTransition.None), (playlist.Route, transition));
        Assert.Same(album, _stack.Show([Album]).Page);
    }

    [Fact]
    public void ARestoredStackBuildsOnlyTheVisiblePage()
    {
        List<Route?> built = [];
        SectionPages<Page> stack = new(route =>
        {
            built.Add(route);
            return new Page(route);
        });
        stack.Show([Album, Artist, Playlist]);
        Assert.Equal([Playlist], built);

        Assert.Equal((Artist, PageTransition.Pop), (stack.Show([Album, Artist]).Page.Route, PageTransition.Pop));
        Assert.Equal([Playlist, Artist], built);
    }

    [Fact]
    public void ClearBuildsTheVisiblePageAgainInPlace()
    {
        Page album = _stack.Show([Album]).Page;
        _stack.Clear();
        (Page again, PageTransition transition) = _stack.Show([Album]);
        Assert.NotSame(album, again);
        Assert.Equal((Album, PageTransition.None), (again.Route, transition));
    }

    private sealed class Page(Route? route)
    {
        public Route? Route => route;
    }
}
