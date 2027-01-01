using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;
using RutaWave.Presentation.Navigation;
using Xunit;

namespace RutaWave.Presentation.Tests.Navigation;

public sealed class MusicLinkTests
{
    private static MusicLink.SectionLink Section(SidebarSection section) => new MusicLink.SectionLink(section);

    private static MusicLink.RouteLink To(Route route) => new MusicLink.RouteLink(route);

    private static MusicLink.PlayLink Play(string? videoId = null, string? playlistId = null) => new MusicLink.PlayLink(new WatchTarget(
        videoId is null ? null : VideoId.Create(videoId), playlistId is null ? null : PlaylistId.Create(playlistId)));

    private static MusicLink.BrowserLink Browser(string url) => new MusicLink.BrowserLink(new Uri(url));

    public static TheoryData<string, MusicLink> Accepted => new()
    {
        { "rutawave://", Section(SidebarSection.Home) },
        { "rutawave://explore", Section(SidebarSection.Explore) },
        { "https://music.youtube.com/library", Section(SidebarSection.Library) },
        { "https://MUSIC.youtube.com/", Section(SidebarSection.Home) },
        { "rutawave://history", To(new Route.History()) },
        { "rutawave://charts", To(new Route.Explore(new ExploreRoute.Charts())) },
        { "https://music.youtube.com/new_releases", To(new Route.Explore(new ExploreRoute.NewReleases())) },
        { "rutawave://moods_and_genres", To(new Route.Explore(new ExploreRoute.Moods())) },
        { "rutawave://watch?v=abc_-1", Play("abc_-1") },
        { "https://music.youtube.com/watch?v=abc&list=PL1&si=x", Play("abc", "PL1") },
        { "https://music.youtube.com/playlist?list=RDCLAK5uy", Play(playlistId: "RDCLAK5uy") },
        { "https://music.youtube.com/playlist?list=OLAK5uy_x", To(new Route.Playlist("VLOLAK5uy_x")) },
        { "rutawave://playlist?list=PL1", To(new Route.Playlist("VLPL1")) },
        { "https://music.youtube.com/browse/MPREb_abc", To(new Route.Album("MPREb_abc")) },
        { "https://music.youtube.com/browse/UCabc", To(new Route.Artist("UCabc")) },
        { "rutawave://channel/UCabc", To(new Route.Artist("UCabc")) },
        { "rutawave://search?q=%20daft%20punk%0A", To(new Route.Search("daft punk", null)) },
        { "rutawave://search?q=daft+punk", To(new Route.Search("daft punk", null)) },
        { "https://music.youtube.com/podcast/PCx", Browser("https://music.youtube.com/podcast/PCx") },
        { "https://music.youtube.com/browse/MPSPabc", To(new Route.Podcast("MPSPabc")) },
        { "https://music.youtube.com/browse/MPED12345678901", Play("12345678901") },
        { "https://music.youtube.com/podcast/MPSPabc", To(new Route.Podcast("MPSPabc")) },
        { "https://music.youtube.com/podcast/PLabc", To(new Route.Podcast("MPSPPLabc")) },
        { "https://music.youtube.com/podcast/PL" + new string('a', 58), To(new Route.Podcast("MPSPPL" + new string('a', 58))) },
        { "https://music.youtube.com/podcast/PL" + new string('a', 60), Browser("https://music.youtube.com/podcast/PL" + new string('a', 60)) },
        { "https://music.youtube.com/browse/VLSE", Section(SidebarSection.Podcasts) },
        { "https://music.youtube.com/playlist?list=SE", Section(SidebarSection.Podcasts) },
        { "https://music.youtube.com/browse/FEmusic_library_non_music_audio_list", Section(SidebarSection.Podcasts) },
        { "https://music.youtube.com/browse/FEmusic_library_non_music_audio_channels_list", Section(SidebarSection.Podcasts) },
        { "https://music.youtube.com/podcast/12345678901", Play("12345678901") },
        // Windows: forms the shell, a browser or a command line can hand over.
        { "RUTAWAVE:explore", Section(SidebarSection.Explore) },
        { "rutawave:///explore/", Section(SidebarSection.Explore) },
        { "https://music.youtube.com", Section(SidebarSection.Home) },
        { "https://music.youtube.com?si=x", Section(SidebarSection.Home) },
        { "https://music.youtube.com/watch?v=abc#t=10", Play("abc") },
        { "rutawave://search?q=%D0%BF%D1%96%D1%81%D0%BD%D1%8F", To(new Route.Search("пісня", null)) },
        { "rutawave://search?q=пісня", To(new Route.Search("пісня", null)) },
        { "rutawave://search?q=a%2Bb%26c=d", To(new Route.Search("a+b&c=d", null)) },
        { "rutawave://search?q=" + new string('a', 200), To(new Route.Search(new string('a', 200), null)) },
        { "rutawave://search?q=" + string.Concat(Enumerable.Repeat("%F0%9F%8E%B5", 200)), To(new Route.Search(string.Concat(Enumerable.Repeat("🎵", 200)), null)) },
    };

    [Theory]
    [MemberData(nameof(Accepted))]
    public void Accepts(string link, MusicLink expected) => Assert.Equal(expected, MusicLink.Parse(link));

    public static TheoryData<string> Rejected =>
    [
        "http://music.youtube.com/watch?v=abc",
        "https://music.youtube.com./watch?v=abc",
        "https://music.youtube.com.evil.com/watch?v=abc",
        "https://www.youtube.com/watch?v=abc",
        "https://youtu.be/abc",
        "https://user@music.youtube.com/watch?v=abc",
        "https://music.youtube.com:8443/watch?v=abc",
        "redwave://watch?v=abc",
        "file:///etc/passwd",
        "rutawave://watch",
        "rutawave://watch?v=a%2Fb",
        "rutawave://watch?v=abc&list=%3Cx%3E",
        "rutawave://watch?v=" + new string('a', 65),
        "rutawave://playlist",
        "rutawave://browse/%2e%2e",
        "rutawave://browse/FEunknown",
        "rutawave://browse/MPEDbad",
        "rutawave://browse/VLPL1/extra",
        "rutawave://channel/abc",
        "rutawave://search",
        "rutawave://search?q=%0A%0A",
        "rutawave://search?q=" + new string('a', 201),
        "rutawave://search?q=e" + string.Concat(Enumerable.Repeat("%CC%81", 201)),
        "rutawave://search?q=%E2%80%8B%E2%80%8E%E2%81%A0",
        "rutawave://unknown",
        "rutawave://explore/extra",
        "rutawave://watch?v=",
        "rutawave://watch?v=a%20b",
        "rutawave://watch?v=caf%C3%A9",
        "rutawave://watch?v=abc&list=",
        "rutawave://watch?list=PL1",
        "rutawave://playlist?list=a.b",
        "rutawave://podcast/a%2Fb",
        "rutawave://podcast/",
        "rutawave://channel/UC%2e%2e",
        "https://music.youtube.com/browse/",
        "https://music.youtube.com/%zz",
        // Windows: a command line can hold anything.
        "",
        "explore",
        "--minimized",
        @"C:\Music\explore",
        "https:",
        "https:/library",
        "https:///library",
        "https:music.youtube.com/library",
        "https://evil.com/?https://music.youtube.com/library",
        "https://evil.com#@music.youtube.com/library",
        @"https://evil.com\@music.youtube.com/library",
        "https://music.youtube.com@evil.com/library",
        "https://music.youtube.com/explore/../library",
        "https://music.youtube.com/%",
        "https://music.youtube.com/%2",
        "https://music.youtube.com/%FF",
        "rutawave://search?q=%FF",
        "rutawave://user@explore",
    ];

    [Theory]
    [MemberData(nameof(Rejected))]
    public void Rejects(string link) => Assert.Null(MusicLink.Parse(link));

    [Fact]
    public void RejectsNoLink() => Assert.Null(MusicLink.Parse(null));

    [Fact]
    public void UsesTheFirstValueOfARepeatedParameter() => Assert.Equal<MusicLink>(Play("a"), MusicLink.Parse("rutawave://watch?v=a&v=b"));
}
