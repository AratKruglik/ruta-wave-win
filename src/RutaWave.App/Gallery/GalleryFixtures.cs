#if DEBUG
using System.Net;
using RutaWave.InnerTube;
using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;

namespace RutaWave.App.Gallery;

/// <summary>Made-up items in every state (macOS <c>PreviewFixtures</c>), and the captured pages the parser tests use.</summary>
internal static class GalleryFixtures
{
    public const string LongName = "Artist With A Very Long Name That Must Truncate In The Row Whatever The Width Of The Window Is, Or Nearly";

    private static readonly ItemRef TestArtist = new("Test Artist", "UCpreview");
    private static readonly ItemRef SecondArtist = new("Second Artist", "UCpreview2");
    private static readonly ItemRef TestAlbum = new("Test Album", "MPREbpreview");
    private static readonly ChartTrend?[] Trends = [ChartTrend.Up, ChartTrend.Down, ChartTrend.Neutral, null];
    private static readonly int?[] PlayedPercents = [null, 40, 100, null, null];

    public static List<Track> Songs { get; } = [.. Enumerable.Range(1, 8).Select(index => MakeSong(index) with
    {
        Rank = new ChartRank(index, Trends[index % 4]),
    })];

    public static List<MusicItem> CardItems { get; } =
    [
        new MusicItem.AlbumItem(new Album(
            "MPREb1", "Test Album", "Album • Test Artist", Artists: [TestArtist], IsExplicit: true)),
        new MusicItem.PlaylistItem(new Playlist("RDCLAK1", "Test Mix", "Mix")),
        new MusicItem.ArtistItem(new Artist("UC1", "Test Artist", "1.2M subscribers")),
        new MusicItem.TrackItem(new Track(
            Id("video1"), "Test Video", Subtitle: "Video • Test Artist & Second Artist", Artists: [TestArtist, SecondArtist], IsVideo: true)),
    ];

    public static List<Episode> Episodes { get; } = [.. Enumerable.Range(1, 5).Select(index => new Episode(
        Id($"episode{index}"),
        $"Episode {index} With A Fairly Long Title",
        $"Nov {index} • Test Show",
        index == 5 ? new ItemRef("Test Show", "MPSPPLpreview1") : null,
        "A long episode description sentence that wraps past the second line of the row. A long episode description sentence. "
            + "A long episode description sentence that wraps past the second line of the row.",
        $"{index * 20} min",
        PlayedPercent: PlayedPercents[index - 1],
        IsAvailable: index != 4))];

    public static List<Artist> Artists { get; } =
    [
        new("UC1", "Test Artist", "1.2M subscribers"),
        new("UC2", LongName, "12 songs"),
        new("UC3", "No Subtitle"),
    ];

    public static List<Artist> RankedArtists { get; } = [.. Enumerable.Range(1, 12).Select(index =>
        new Artist($"UC{index}", $"Artist {index}", $"{index}.2M subscribers", Rank: new ChartRank(index, Trends[index % 4])))];

    public static List<Shelf> Shelves { get; } =
    [
        new(null, ShelfLayout.Grid,
        [
            Link("New releases", BrowseTarget.NewReleases),
            Link("Charts", BrowseTarget.Charts),
            Link("Moods & genres", BrowseTarget.MoodsAndGenres),
        ]),
        new("Quick picks", ShelfLayout.Rows, [.. Songs.Concat(Songs).Select(song => new MusicItem.TrackItem(song with { Rank = null }))],
            "Start radio from a song"),
        new("Mixed for you", ShelfLayout.Cards, [.. CardItems, .. CardItems, .. CardItems], "Test user", new BrowseTarget("FEmusic_mixed_for_you")),
        new("Moods & genres", ShelfLayout.Grid,
        [
            Link("Chill", new BrowseTarget("FEmusic_moods_and_genres_category", "p1"), 4288988671),
            Link("Commute", new BrowseTarget("FEmusic_moods_and_genres_category", "p2"), 4294951424),
            Link("Energize", new BrowseTarget("FEmusic_moods_and_genres_category", "p3")),
        ]),
        new("Top artists", ShelfLayout.Rows, [.. RankedArtists.Select(artist => new MusicItem.ArtistItem(artist))]),
        new("Top songs", ShelfLayout.List, [.. Songs.Select(song => new MusicItem.TrackItem(song))]),
        new("Albums", ShelfLayout.Grid, [.. CardItems, .. CardItems]),
    ];

    public static List<Chip> Chips { get; } =
    [
        .. new[] { "Relax", "Workout", "Focus", "Commute", "Energize", "Feel good", "Party", "Romance", "Sad", "Sleep", "Podcasts" }
            .Select(title => new Chip(title, IsSelected: title == "Workout")),
    ];

    /// <summary>A row with everything a real playlist row has, so its scrolling can be judged.</summary>
    public static Track MakeSong(int index) => new(
        Id($"preview{index}"),
        $"Track {index} With A Fairly Long Name",
        Artists: index % 4 == 2 ? [TestArtist, SecondArtist] : [TestArtist],
        Album: TestAlbum,
        Duration: TimeSpan.FromSeconds(190 + index),
        IsExplicit: index % 3 == 0,
        ThumbnailUrl: new Uri("https://i.ytimg.com/vi/dQw4w9WgXcQ/mqdefault.jpg"),
        IsVideo: true);

    /// <summary>A captured page of the parser tests.</summary>
    public static async Task<IReadOnlyList<Shelf>> PageAsync(string name)
    {
        byte[] body = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", $"{name}.json"));
        using InnerTubeClient client = new(new NoSession(), (_, _) => Task.FromResult((HttpStatusCode.OK, body)));
        return name switch
        {
            "artist" => (await client.ArtistAsync(new BrowseTarget("UCr_iyUANcn9OX_yy9piYoLw"))).Shelves,
            "charts" => (await client.ChartsAsync()).Page.Shelves.Items,
            _ => (await client.HomeAsync()).Shelves.Items,
        };
    }

    private static MusicItem.LinkItem Link(string title, BrowseTarget target, uint? stripe = null) =>
        new MusicItem.LinkItem(new NavigationLink(title, target, stripe));

    private static VideoId Id(string value) =>
        VideoId.TryCreate(value, out VideoId id) ? id : throw new ArgumentException("Not a video id.", nameof(value));

    private sealed class NoSession : ISessionProvider
    {
        public Task<Credentials?> CurrentCredentialsAsync(CancellationToken cancellationToken = default) => Task.FromResult<Credentials?>(null);

        public Task<bool> ExpireSessionAsync(IReadOnlyList<SessionCookie> cookies, CancellationToken cancellationToken = default) =>
            Task.FromResult(false);
    }
}
#endif
