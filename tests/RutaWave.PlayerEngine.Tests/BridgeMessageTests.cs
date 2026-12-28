using System.Text;
using RutaWave.Music.Playback;
using RutaWave.Music.SharedKernel;
using Xunit;

namespace RutaWave.PlayerEngine.Tests;

public class BridgeMessageTests
{
    [Fact]
    public void DecodesKnownTypes()
    {
        Assert.Equal(new BridgeMessage.Ready(), BridgeMessage.Decode("""{"type":"ready"}"""));
        Assert.Equal(new BridgeMessage.Time(4.5), BridgeMessage.Decode("""{"type":"time","time":4.5}"""));
        Assert.Equal(new BridgeMessage.Playback(true, 1), BridgeMessage.Decode("""{"type":"playback","paused":true,"time":1}"""));
    }

    [Fact]
    public void DecodesSong()
    {
        const string body = """{"type":"song","videoDetails":{"videoId":"abc","title":"T (Official Video)","author":"A"}}""";
        BridgeMessage.Song song = Assert.IsType<BridgeMessage.Song>(BridgeMessage.Decode(body));
        Assert.Equal("T", song.Info.Title);
    }

    [Theory]
    [InlineData("""{"type":"unknown"}""")]
    [InlineData("""{"type":"time"}""")]
    [InlineData("""{"type":"time","time":-1}""")]
    [InlineData("""{"type":"playback","time":1}""")]
    [InlineData("""{"type":"song","videoDetails":{"videoId":"a&b","title":"T","author":"A"}}""")]
    [InlineData("""{"type":"song"}""")]
    [InlineData("not json")]
    [InlineData("")]
    [InlineData("""{"type":"\ud83d"}""")]
    [InlineData("""{"type":"like","status":"LIKE","videoId":"\ud83d"}""")]
    [InlineData("""{"type":"song","videoDetails":{"videoId":"abc","title":"Hi \ud83d","author":"A"}}""")]
    [InlineData("""{"type":"queue","items":[{"videoId":"abc","title":"x\ud83d","artist":"A"}]}""")]
    [InlineData("""{"type":"ready","paused":"x"}""")]
    [InlineData("""{"type":"time","time":1,"volume":"abc"}""")]
    [InlineData("""{"type":"ready","muted":1}""")]
    [InlineData("""{"type":"ready","status":1}""")]
    [InlineData("""{"type":"ready","repeatMode":1}""")]
    [InlineData("""{"type":"ready","shuffle":"x"}""")]
    [InlineData("""{"type":"ready","items":{}}""")]
    [InlineData("""{"type":"ready","items":[{"videoId":"abc","title":"T"}]}""")]
    [InlineData("""{"type":"ready","offset":1.5}""")]
    [InlineData("""{"type":"ready","offset":"1"}""")]
    [InlineData("""{"type":"ready","ad":"x"}""")]
    [InlineData("""{"type":"ready","buffering":0}""")]
    [InlineData("""{"type":"ready","kind":1}""")]
    [InlineData("""{"type":"ready","videoId":1}""")]
    [InlineData("""{"type":"song","videoId":1,"videoDetails":{"videoId":"abc","title":"T","author":"A"}}""")]
    [InlineData("""{"type":"song","videoDetails":{"videoId":"abc","title":"T","author":"A","thumbnail":"x"}}""")]
    [InlineData("""{"type":"song","videoDetails":{"videoId":"abc","title":"T","author":"A","thumbnail":{}}}""")]
    [InlineData("""{"type":"song","videoDetails":{"videoId":"abc","title":"T","author":"A","thumbnail":{"thumbnails":"x"}}}""")]
    [InlineData("""{"type":"song","videoDetails":{"videoId":"abc","title":"T","author":"A","thumbnail":{"thumbnails":[{"url":1}]}}}""")]
    [InlineData("""{"type":"song","videoDetails":{"videoId":"abc","title":"T","author":"A","thumbnail":{"thumbnails":[{},{"url":"https://lh3.googleusercontent.com/a"}]}}}""")]
    [InlineData("""{"type":"song","videoDetails":{"videoId":"abc","title":"T","author":"A"},"microformat":"x"}""")]
    [InlineData("""{"type":"song","videoDetails":{"videoId":"abc","title":"T","author":"A"},"microformat":{"microformatDataRenderer":"x"}}""")]
    public void DropsMalformed(string body)
    {
        Assert.Null(BridgeMessage.Decode(body));
    }

    [Fact]
    public void KeepsWhatSwiftDecodes()
    {
        Assert.Equal(
            new BridgeMessage.Ready(),
            BridgeMessage.Decode("""{"type":"ready","paused":null,"items":null,"offset":1.0,"videoId":null,"other":"\ud83d"}"""));
        const string song = """{"type":"song","videoDetails":{"videoId":"abc","title":"T","author":"A","thumbnail":null},"microformat":{"microformatDataRenderer":{"urlCanonical":"\ud83d","pageOwnerDetails":5}}}""";
        Assert.IsType<BridgeMessage.Song>(BridgeMessage.Decode(song));
        Assert.IsType<BridgeMessage.Song>(BridgeMessage.Decode(song.Replace("""{"urlCanonical":"\ud83d","pageOwnerDetails":5}""", "null")));
    }

    [Fact]
    public void DropsNonFiniteTime()
    {
        Assert.Null(BridgeMessage.Decode("""{"type":"time","time":1e999}"""));
    }

    [Fact]
    public void DropsNullBody()
    {
        Assert.Null(BridgeMessage.Decode(null));
    }

    [Fact]
    public void DropsOversizeBody()
    {
        string body = $"{{\"type\":\"ready\",\"pad\":\"{new string('a', BridgeMessage.MaxBytes)}\"}}";
        Assert.Null(BridgeMessage.Decode(body));
    }
}

public class NewBridgeMessageTests
{
    private static string QueueBody(int rows, string? @override = null)
    {
        string row = @override ?? """{"videoId":"abc","title":"T","artist":"A","length":"3:00"}""";
        return """{"type":"queue","items":[""" + string.Join(',', Enumerable.Repeat(row, rows)) + "]}";
    }

    [Fact]
    public void DecodesNewTypes()
    {
        Assert.Equal(new BridgeMessage.Volume(0.5, true), BridgeMessage.Decode("""{"type":"volume","volume":50,"muted":true}"""));
        Assert.Equal(new BridgeMessage.Like(LikeStatus.Dislike, null), BridgeMessage.Decode("""{"type":"like","status":"DISLIKE"}"""));
        Assert.Equal(new BridgeMessage.Like(LikeStatus.Like, VideoId.Create("abc")), BridgeMessage.Decode("""{"type":"like","status":"LIKE","videoId":"abc"}"""));
        Assert.Equal(new BridgeMessage.Like(LikeStatus.Like, null), BridgeMessage.Decode("""{"type":"like","status":"LIKE","videoId":"a b"}"""));
        Assert.Equal(new BridgeMessage.Repeat(RepeatMode.One), BridgeMessage.Decode("""{"type":"repeat","repeatMode":"ONE"}"""));
        Assert.Equal(new BridgeMessage.Shuffle(true), BridgeMessage.Decode("""{"type":"shuffle","shuffle":true}"""));
        Assert.Equal(new BridgeMessage.Ad(true), BridgeMessage.Decode("""{"type":"ad","ad":true}"""));
        Assert.Equal(new BridgeMessage.Buffering(true), BridgeMessage.Decode("""{"type":"buffering","buffering":true}"""));
        Assert.Equal(new BridgeMessage.Buffering(false), BridgeMessage.Decode("""{"type":"buffering","buffering":false}"""));
        Assert.Null(BridgeMessage.Decode("""{"type":"buffering"}"""));
        Assert.Equal(new BridgeMessage.Unavailable(VideoId.Create("abc")), BridgeMessage.Decode("""{"type":"error","kind":"unavailable","videoId":"abc"}"""));
    }

    [Theory]
    [InlineData("""{"type":"volume","volume":101,"muted":false}""")]
    [InlineData("""{"type":"volume","volume":-1,"muted":false}""")]
    [InlineData("""{"type":"volume","volume":1e999,"muted":false}""")]
    [InlineData("""{"type":"volume","volume":5}""")]
    [InlineData("""{"type":"like","status":"MAYBE"}""")]
    [InlineData("""{"type":"like"}""")]
    [InlineData("""{"type":"repeat","repeatMode":"all"}""")]
    [InlineData("""{"type":"shuffle"}""")]
    [InlineData("""{"type":"ad"}""")]
    [InlineData("""{"type":"error","kind":"other","videoId":"abc"}""")]
    [InlineData("""{"type":"error","kind":"unavailable","videoId":"a&b"}""")]
    [InlineData("""{"type":"error","kind":"unavailable"}""")]
    public void DropsMalformedNewTypes(string body)
    {
        Assert.Null(BridgeMessage.Decode(body));
    }

    [Fact]
    public void DecodesQueueFixture()
    {
        string body = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queue.json"));
        BridgeMessage.Queue queue = Assert.IsType<BridgeMessage.Queue>(BridgeMessage.Decode(body));
        Assert.Equal([VideoId.Create("aaaaaaaaaaa"), VideoId.Create("bbbbbbbbbbb"), VideoId.Create("ccccccccccc")], queue.Items.Select(i => i.VideoId).ToArray());
        Assert.Equal([true, false, false], queue.Items.Select(i => i.IsCurrent).ToArray());
        Assert.Equal([212.0, 3723.0, 0.0], queue.Items.Select(i => i.Duration).ToArray());
        Assert.NotNull(queue.Items[0].ArtworkUrl);
        Assert.Equal("SET1", queue.Items[0].PlaylistSetVideoId);
    }

    [Fact]
    public void AcceptsExactlyMaxQueueRows()
    {
        BridgeMessage.Queue queue = Assert.IsType<BridgeMessage.Queue>(BridgeMessage.Decode(QueueBody(PlayerRules.MaxQueueItems)));
        Assert.Equal(PlayerRules.MaxQueueItems, queue.Items.Count);
    }

    [Fact]
    public void QueueOffsetIsDecodedAndValidated()
    {
        const string row = """{"videoId":"abc","title":"T","artist":"A"}""";
        BridgeMessage.Queue queue = Assert.IsType<BridgeMessage.Queue>(BridgeMessage.Decode("""{"type":"queue","offset":700,"items":[""" + row + "]}"));
        Assert.Equal(700, queue.Offset);
        Assert.Null(BridgeMessage.Decode("""{"type":"queue","offset":-1,"items":[""" + row + "]}"));
        Assert.Null(BridgeMessage.Decode("""{"type":"queue","offset":9223372036854775807,"items":[""" + row + "]}"));
    }

    [Fact]
    public void RejectsTooManyRows()
    {
        Assert.Null(BridgeMessage.Decode(QueueBody(PlayerRules.MaxQueueItems + 1)));
    }

    [Theory]
    [InlineData("x:yz")]
    [InlineData("-1:00")]
    [InlineData("LIVE")]
    public void UnknownLengthKeepsTheRow(string length)
    {
        string body = $"{{\"type\":\"queue\",\"items\":[{{\"videoId\":\"abc\",\"title\":\"T\",\"artist\":\"A\",\"length\":\"{length}\"}}]}}";
        BridgeMessage.Queue queue = Assert.IsType<BridgeMessage.Queue>(BridgeMessage.Decode(body));
        Assert.Equal([0.0], queue.Items.Select(i => i.Duration).ToArray());
    }

    [Theory]
    [InlineData("""{"videoId":"a&b","title":"T","artist":"A"}""")]
    [InlineData("""{"videoId":"abc","title":"T"}""")]
    public void OneBadRowRejectsWholeQueue(string row)
    {
        string body = """{"type":"queue","items":[{"videoId":"abc","title":"T","artist":"A"},""" + row + "]}";
        Assert.Null(BridgeMessage.Decode(body));
    }

    [Fact]
    public void DropsOversizeQueue()
    {
        string row = $"{{\"videoId\":\"abc\",\"title\":\"{new string('x', 2000)}\",\"artist\":\"A\"}}";
        Assert.Null(BridgeMessage.Decode(QueueBody(200, row)));
    }

    [Fact]
    public void CapsLongNamesAndDropsForeignArtwork()
    {
        string row = $"{{\"videoId\":\"abc\",\"title\":\"{new string('x', 2000)}\",\"artist\":\"A\",\"artwork\":\"https://evil.example/a.jpg\"}}";
        BridgeMessage.Queue queue = Assert.IsType<BridgeMessage.Queue>(BridgeMessage.Decode(QueueBody(1, row)));
        Assert.Equal(1024, Encoding.UTF8.GetByteCount(queue.Items[0].Title));
        Assert.Null(queue.Items[0].ArtworkUrl);
    }

    [Theory]
    [InlineData("""{"type":"like","status":"LIKE","videoId":123}""")]
    [InlineData("""{"type":"like","status":"LIKE","videoId":true}""")]
    [InlineData("""{"type":"like","status":"LIKE","videoId":[]}""")]
    [InlineData("""{"type":"like","status":"LIKE","videoId":{}}""")]
    public void DropsLikeWithNonStringVideoId(string body)
    {
        Assert.Null(BridgeMessage.Decode(body));
    }

    [Theory]
    [InlineData("""{"videoId":"abc","title":"T","artist":"A","setId":123}""")]
    [InlineData("""{"videoId":"abc","title":"T","artist":"A","length":123}""")]
    [InlineData("""{"videoId":"abc","title":"T","artist":"A","artwork":123}""")]
    [InlineData("""{"videoId":"abc","title":"T","artist":"A","title":123}""")]
    [InlineData("""{"videoId":"abc","title":"T","artist":123}""")]
    [InlineData("""{"videoId":123,"title":"T","artist":"A"}""")]
    public void DropsQueueWithNonStringOptionalFields(string row)
    {
        string body = """{"type":"queue","items":[""" + row + "]}";
        Assert.Null(BridgeMessage.Decode(body));
    }

    [Theory]
    [InlineData("""{"type":"song","videoDetails":{"videoId":"abc","title":"T","author":"A","lengthSeconds":123}}""")]
    [InlineData("""{"type":"song","videoDetails":{"videoId":"abc","title":"T","author":"A","musicVideoType":123}}""")]
    public void DropsSongWithNonStringDetailsFields(string body)
    {
        Assert.Null(BridgeMessage.Decode(body));
    }

    [Fact]
    public void QueueSupportsStructuralEquality()
    {
        QueueEntry first = new(VideoId.Create("abc"), "T1", "A1", null, 120, IsCurrent: true, PlaylistSetVideoId: "S1");
        QueueEntry second = new(VideoId.Create("def"), "T2", "A2", null, 180, IsCurrent: false, PlaylistSetVideoId: "S2");

        BridgeMessage.Queue a = new(new EquatableList<QueueEntry>([first, second]), 10);
        BridgeMessage.Queue b = new(new EquatableList<QueueEntry>([first, second]), 10);
        BridgeMessage.Queue differentOffset = new(new EquatableList<QueueEntry>([first, second]), 11);
        BridgeMessage.Queue differentItems = new(new EquatableList<QueueEntry>([first]), 10);

        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.NotEqual(a, differentOffset);
        Assert.NotEqual(a, differentItems);
    }
}
