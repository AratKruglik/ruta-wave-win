using System.Text.Json.Nodes;
using RutaWave.InnerTube.Tests.Support;
using RutaWave.Music.Catalog;
using RutaWave.Music.Lyrics;
using RutaWave.Music.Playback;
using RutaWave.Music.SharedKernel;
using Xunit;

namespace RutaWave.InnerTube.Tests;

public sealed class WatchLyricsClientTests
{
    private static readonly Credentials TestCredentials = new(
        new EquatableList<SessionCookie>([new SessionCookie("SAPISID", "test-sapisid", ".youtube.com", "/", null)]));

    private static JsonNode Body(CapturedRequest request)
    {
        Assert.NotNull(request.Body);
        return JsonNode.Parse(request.Body)!;
    }

    [Fact]
    public async Task WatchNextAndContinuationSendNextEndpointBodies()
    {
        Script script = new([Step.Fixture("next-radio"), Step.Fixture("next-continuation")]);
        InnerTubeClient client = script.CreateClient();
        WatchTarget target = new(VideoId.Create("jNY_wLukVW0"), PlaylistId.Create("RDAMVMjNY_wLukVW0"), "wAEB");

        WatchNext next = await client.WatchNextAsync(target, TestContext.Current.CancellationToken);
        Assert.Equal("/youtubei/v1/next", script.Requests[0].Uri?.AbsolutePath);
        JsonNode sent = Body(script.Requests[0]);
        Assert.Equal("jNY_wLukVW0", sent.Get("videoId").AsString());
        Assert.Equal("RDAMVMjNY_wLukVW0", sent.Get("playlistId").AsString());
        Assert.Equal("wAEB", sent.Get("params").AsString());
        Assert.Equal("PLACEHOLDER_CONTINUATION_1", next.Queue.Continuation);

        Page<QueueItem> more = await client.WatchNextContinuationAsync(next.Queue.Continuation!, TestContext.Current.CancellationToken);
        Assert.Equal("/youtubei/v1/next", script.Requests[1].Uri?.AbsolutePath);
        Assert.Equal("PLACEHOLDER_CONTINUATION_1", Body(script.Requests[1]).Get("continuation").AsString());
        Assert.Equal(2, more.Items.Count);
    }

    [Fact]
    public async Task LyricsSendsBrowseRequestAndReturnsText()
    {
        Script script = new([Step.Fixture("lyrics"), Step.Fixture("lyrics-none")]);
        InnerTubeClient client = script.CreateClient();

        Lyrics? found = await client.LyricsAsync("MPLYt_123", TestContext.Current.CancellationToken);
        Assert.Equal("/youtubei/v1/browse", script.Requests[0].Uri?.AbsolutePath);
        Assert.Equal("MPLYt_123", Body(script.Requests[0]).Get("browseId").AsString());
        Assert.NotNull(found);
        Assert.Equal("Source: LyricFind", found.Source);

        Assert.Null(await client.LyricsAsync("MPLYt_none", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task TimedLyricsUsesMobileGuestWithNoCookiesNoOriginAndNoVisitorId()
    {
        GuestVisitor visitor = new();
        visitor.Accept("CgtTWU5USEVUSUMxMjM%3D", visitor.GetSnapshot().Generation);
        Script script = new([Step.Fixture("timed-lyrics")]);
        InnerTubeClient client = script.CreateClient(TestCredentials, guestVisitor: visitor);

        TimedLyrics? lyrics = await client.TimedLyricsAsync("MPLYt_timed", TestContext.Current.CancellationToken);
        Assert.NotNull(lyrics);
        Assert.Equal(8, lyrics.Lines.Count);

        CapturedRequest sent = script.Requests[0];
        Assert.Equal("/youtubei/v1/browse", sent.Uri?.AbsolutePath);
        foreach (string header in new[] { "Cookie", "Authorization", "X-Goog-AuthUser", "X-Goog-Visitor-Id", "Origin", "X-Origin" })
        {
            Assert.False(sent.Headers.ContainsKey(header), $"Unexpected header: {header}");
        }

        Assert.True(sent.Headers.TryGetValue("User-Agent", out string[]? userAgents));
        Assert.StartsWith("com.google.android.apps.youtube.music/7.27.52", string.Join(" ", userAgents!), StringComparison.Ordinal);

        JsonNode body = Body(sent);
        Assert.Equal("ANDROID_MUSIC", body.Get("context").Get("client").Get("clientName").AsString());
        Assert.Equal("7.27.52", body.Get("context").Get("client").Get("clientVersion").AsString());
        Assert.Equal("MPLYt_timed", body.Get("browseId").AsString());
    }
}
