using System.Text;
using RutaWave.Music.SharedKernel;
using Xunit;

namespace RutaWave.PlayerEngine.Tests;

public class SongInfoTests
{
    private static byte[] LoadFixture(string name) =>
        File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));

    private static SongInfoParser.Parsed? Parse(string json, bool usePodcastParticipantAsArtist = false) =>
        SongInfoParser.Parse(Encoding.UTF8.GetBytes(json), usePodcastParticipantAsArtist);

    [Fact]
    public void ParsesFixture()
    {
        SongInfoParser.Parsed? parsed = SongInfoParser.Parse(LoadFixture("player-response.json"));
        Assert.NotNull(parsed);
        var song = parsed.Value.Song;
        Assert.Equal(VideoId.Create("dQw4w9WgXcQ"), song.VideoId);
        Assert.Equal("Never Gonna Give You Up", song.Title);
        Assert.Equal("Rick Astley", song.Artist);
        Assert.Equal(213, song.Duration);
        Assert.Equal(new Uri("https://music.youtube.com/watch?v=dQw4w9WgXcQ"), song.Url);
        Assert.Equal(PlaylistId.Create("RDAMVMdQw4w9WgXcQ"), song.PlaylistId);
        Assert.Equal(new Uri("https://lh3.googleusercontent.com/example-cover=w544-h544-l90-rj"), song.ArtworkUrl);
        Assert.Equal(new Uri("https://lh3.googleusercontent.com/example-cover=w544-h544-l90-rj?sqp=large"), parsed.Value.ArtworkWithQuery);
    }

    [Theory]
    [InlineData("nan")]
    [InlineData("inf")]
    [InlineData("1e999")]
    [InlineData("-1")]
    public void RejectsNonFiniteOrNegativeDuration(string length)
    {
        SongInfoParser.Parsed? parsed = Parse($"{{\"videoDetails\":{{\"videoId\":\"abc\",\"title\":\"T\",\"author\":\"A\",\"lengthSeconds\":\"{length}\"}}}}");
        Assert.NotNull(parsed);
        Assert.Equal(0, parsed.Value.Song.Duration);
    }

    [Fact]
    public void CapsHugeTitle()
    {
        string title = new string(' ', 200_000) + "x";
        SongInfoParser.Parsed? parsed = Parse($"{{\"videoDetails\":{{\"videoId\":\"abc\",\"title\":\"{title}\",\"author\":\"A\"}}}}");
        Assert.NotNull(parsed);
        Assert.True(Encoding.UTF8.GetByteCount(parsed.Value.Song.Title) <= 1024);
    }

    [Fact]
    public void MissingMicroformatAndThumbnails()
    {
        SongInfoParser.Parsed? parsed = Parse("""{"videoDetails":{"videoId":"abc","title":"T","author":"A"}}""");
        Assert.NotNull(parsed);
        Assert.Null(parsed.Value.Song.PlaylistId);
        Assert.Null(parsed.Value.Song.ArtworkUrl);
        Assert.Equal(0, parsed.Value.Song.Duration);
    }

    [Fact]
    public void EmptyThumbnailsAndZeroLength()
    {
        SongInfoParser.Parsed? parsed = Parse("""{"videoDetails":{"videoId":"abc","title":"T","author":"A","lengthSeconds":"0","thumbnail":{"thumbnails":[]}}}""");
        Assert.NotNull(parsed);
        Assert.Null(parsed.Value.Song.ArtworkUrl);
        Assert.Equal(0, parsed.Value.Song.Duration);
    }

    [Fact]
    public void ForeignArtworkHostIsDropped()
    {
        SongInfoParser.Parsed? parsed = Parse("""{"videoDetails":{"videoId":"abc","title":"T","author":"A","thumbnail":{"thumbnails":[{"url":"https://evil.example/a.jpg?x=1"}]}}}""");
        Assert.NotNull(parsed);
        Assert.Null(parsed.Value.Song.ArtworkUrl);
        Assert.Null(parsed.Value.ArtworkWithQuery);
    }

    [Fact]
    public void InvalidVideoIdFails()
    {
        Assert.Null(Parse("""{"videoDetails":{"videoId":"a&list=x","title":"T","author":"A"}}"""));
    }

    [Fact]
    public async Task ArtworkFallsBackWhenStrippedUnreachable()
    {
        Uri stripped = new("https://i.ytimg.com/a");
        Uri original = new("https://i.ytimg.com/a?q=1");
        Assert.Equal(stripped, await PlayerRules.ResolveArtworkAsync(stripped, original, _ => Task.FromResult(true)));
        Assert.Equal(original, await PlayerRules.ResolveArtworkAsync(stripped, original, _ => Task.FromResult(false)));
    }

    [Fact]
    public void EpisodeArtistIsTheChannelOwnerByDefault()
    {
        SongInfoParser.Parsed? parsed = SongInfoParser.Parse(LoadFixture("player-response-episode.json"));
        Assert.NotNull(parsed);
        Assert.Equal("PowerfulJRE", parsed.Value.Song.Artist);
    }

    [Fact]
    public void EpisodeArtistIsTheShowWhenParticipantIsPreferred()
    {
        SongInfoParser.Parsed? parsed = SongInfoParser.Parse(LoadFixture("player-response-episode.json"), usePodcastParticipantAsArtist: true);
        Assert.NotNull(parsed);
        Assert.Equal("The Joe Rogan Experience", parsed.Value.Song.Artist);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NonEpisodeArtistIsTheAuthorEitherWay(bool participant)
    {
        const string json = """{"videoDetails":{"videoId":"abc","title":"T","author":"A","musicVideoType":"MUSIC_VIDEO_TYPE_ATV"},"microformat":{"microformatDataRenderer":{"pageOwnerDetails":{"name":"Owner"}}}}""";
        Assert.Equal("A", Parse(json, participant)?.Song.Artist);
    }

    [Fact]
    public void EpisodeWithoutOwnerKeepsTheAuthor()
    {
        const string json = """{"videoDetails":{"videoId":"abc","title":"T","author":"Show","musicVideoType":"MUSIC_VIDEO_TYPE_PODCAST_EPISODE"}}""";
        Assert.Equal("Show", Parse(json)?.Song.Artist);
    }

    [Theory]
    [InlineData("\"pageOwnerDetails\":\"x\"")]
    [InlineData("\"pageOwnerDetails\":{\"name\":{\"runs\":[]}}")]
    [InlineData("\"urlCanonical\":{}")]
    public void MicroformatTypeDriftStillParses(string field)
    {
        string json = """{"videoDetails":{"videoId":"abc","title":"T","author":"Show","musicVideoType":"MUSIC_VIDEO_TYPE_PODCAST_EPISODE"},"microformat":{"microformatDataRenderer":{""" + field + "}}}";
        Assert.Equal("Show", Parse(json)?.Song.Artist);
    }
}
