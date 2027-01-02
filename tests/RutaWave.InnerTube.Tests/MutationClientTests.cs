using System.Text.Json.Nodes;
using RutaWave.InnerTube.Tests.Support;
using RutaWave.Music.Catalog;
using RutaWave.Music.Library;
using RutaWave.Music.SharedKernel;
using Xunit;

namespace RutaWave.InnerTube.Tests;

public sealed class MutationClientTests
{
    private static readonly Credentials TestCredentials = new(
        new EquatableList<SessionCookie>([new SessionCookie("SAPISID", "test-sapisid", ".youtube.com", "/", null)]));

    private static JsonNode Body(CapturedRequest request)
    {
        Assert.NotNull(request.Body);
        return JsonNode.Parse(request.Body)!;
    }

    private static Step Ok(string json = "{}") => Step.Status(200, json);

    [Theory]
    [InlineData(Rating.Like, "like")]
    [InlineData(Rating.Dislike, "dislike")]
    [InlineData(Rating.Indifferent, "removelike")]
    public async Task RateVideoSendsTheEndpointAndTarget(Rating rating, string path)
    {
        Script script = new([Ok()]);
        await script.CreateClient(TestCredentials).RateVideoAsync(VideoId.Create("v1"), rating, TestContext.Current.CancellationToken);
        CapturedRequest request = script.Requests[0];
        Assert.Equal($"/youtubei/v1/like/{path}", request.Uri?.AbsolutePath);
        Assert.Equal("v1", Body(request).Get("target").Get("videoId").AsString());
        Assert.True(request.Headers.TryGetValue("Authorization", out string[]? auth));
        Assert.StartsWith("SAPISIDHASH", auth![0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task NonJSONSuccessBodyStillSucceeds()
    {
        Script script = new([Ok(string.Empty)]);
        await script.CreateClient(TestCredentials).RateVideoAsync(VideoId.Create("v1"), Rating.Like, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task RatePlaylistStripsVL()
    {
        Script script = new([Ok()]);
        await script.CreateClient(TestCredentials).RatePlaylistAsync("VLPLabc", Rating.Like, TestContext.Current.CancellationToken);
        Assert.Equal("PLabc", Body(script.Requests[0]).Get("target").Get("playlistId").AsString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("VL")]
    [InlineData("LM")]
    [InlineData("VLLM")]
    public async Task RatePlaylistRejectsEmptyAndLikedMusic(string id)
    {
        Script script = new([Ok()]);
        InnerTubeException ex = await Assert.ThrowsAsync<InnerTubeException>(
            () => script.CreateClient(TestCredentials).RatePlaylistAsync(id, Rating.Like, TestContext.Current.CancellationToken));
        Assert.Equal(InnerTubeErrorKind.InvalidArgument, ex.Kind);
        Assert.Empty(script.Requests);
    }

    [Fact]
    public async Task CreateSendsTrimmedTitleAndPrivateByDefault()
    {
        Script script = new([Step.Fixture("playlist-create")]);
        PlaylistId id = await script.CreateClient(TestCredentials).CreatePlaylistAsync("  Mix \n", cancellationToken: TestContext.Current.CancellationToken);
        JsonNode sent = Body(script.Requests[0]);
        Assert.Equal("/youtubei/v1/playlist/create", script.Requests[0].Uri?.AbsolutePath);
        Assert.Equal("PLplaceholder00000000000000000000", id.RawValue);
        Assert.Equal("Mix", sent.Get("title").AsString());
        Assert.Equal("PRIVATE", sent.Get("privacyStatus").AsString());
        Assert.Equal(string.Empty, sent.Get("description").AsString());
        Assert.Null(sent.Get("videoIds"));
    }

    [Fact]
    public async Task CreateSendsVideoIdsAndPrivacy()
    {
        Script script = new([Step.Fixture("playlist-create")]);
        _ = await script.CreateClient(TestCredentials).CreatePlaylistAsync(
            "Mix",
            description: "d",
            privacy: PlaylistPrivacy.Unlisted,
            videoIds: [VideoId.Create("a"), VideoId.Create("b")],
            cancellationToken: TestContext.Current.CancellationToken);
        JsonNode sent = Body(script.Requests[0]);
        Assert.Equal(["a", "b"], sent.Get("videoIds")?.AsArray().Select(static n => n.AsString()));
        Assert.Equal("UNLISTED", sent.Get("privacyStatus").AsString());
    }

    [Fact]
    public async Task CreateTitleLimitsCountCharacters()
    {
        Script script = new([Step.Fixture("playlist-create")]);
        InnerTubeClient client = script.CreateClient(TestCredentials);
        _ = await client.CreatePlaylistAsync(string.Concat(Enumerable.Repeat("🎵", 150)), cancellationToken: TestContext.Current.CancellationToken);

        InnerTubeException tooLong = await Assert.ThrowsAsync<InnerTubeException>(
            () => client.CreatePlaylistAsync(string.Concat(Enumerable.Repeat("🎵", 151)), cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(InnerTubeErrorKind.InvalidArgument, tooLong.Kind);

        InnerTubeException blank = await Assert.ThrowsAsync<InnerTubeException>(
            () => client.CreatePlaylistAsync(" \n ", cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(InnerTubeErrorKind.InvalidArgument, blank.Kind);
        Assert.Single(script.Requests);
    }

    [Fact]
    public async Task CreateWithoutPlaylistIdIsUnexpected()
    {
        Script script = new([Ok("{}")]);
        InnerTubeException ex = await Assert.ThrowsAsync<InnerTubeException>(
            () => script.CreateClient(TestCredentials).CreatePlaylistAsync("x", cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(InnerTubeErrorKind.UnexpectedResponse, ex.Kind);
    }

    [Fact]
    public async Task DeleteStripsVL()
    {
        Script script = new([Ok()]);
        await script.CreateClient(TestCredentials).DeletePlaylistAsync("VLPLabc", TestContext.Current.CancellationToken);
        Assert.Equal("/youtubei/v1/playlist/delete", script.Requests[0].Uri?.AbsolutePath);
        Assert.Equal("PLabc", Body(script.Requests[0]).Get("playlistId").AsString());
    }

    [Fact]
    public async Task DeleteRejectsLikedMusic()
    {
        Script script = new([Ok()]);
        InnerTubeException ex = await Assert.ThrowsAsync<InnerTubeException>(
            () => script.CreateClient(TestCredentials).DeletePlaylistAsync("LM", TestContext.Current.CancellationToken));
        Assert.Equal(InnerTubeErrorKind.InvalidArgument, ex.Kind);
        Assert.Empty(script.Requests);
    }

    [Fact]
    public async Task EditSendsEveryActionInOneRequestInOrder()
    {
        Script script = new([Step.Fixture("edit-playlist")]);
        IReadOnlyList<AddedPlaylistRow> rows = await script.CreateClient(TestCredentials).EditPlaylistAsync(
            "VLPLabc",
            [
                new PlaylistEdit.Add(VideoId.Create("v1")),
                new PlaylistEdit.Remove(VideoId.Create("v2"), "s2"),
                new PlaylistEdit.Move("s3", "s4"),
                new PlaylistEdit.Move("s5", null),
                new PlaylistEdit.Rename(" New "),
                new PlaylistEdit.SetDescription("d"),
                new PlaylistEdit.SetPrivacy(PlaylistPrivacy.Public),
            ],
            TestContext.Current.CancellationToken);

        Assert.Single(script.Requests);
        Assert.Equal("/youtubei/v1/browse/edit_playlist", script.Requests[0].Uri?.AbsolutePath);
        JsonNode sent = Body(script.Requests[0]);
        Assert.Equal("PLabc", sent.Get("playlistId").AsString());
        JsonArray? actions = sent.Get("actions")?.AsArray();
        Assert.NotNull(actions);
        Assert.Equal(7, actions.Count);

        static Dictionary<string, string?> ToMap(JsonNode? node) =>
            node is JsonObject obj
                ? obj.ToDictionary(static kvp => kvp.Key, static kvp => kvp.Value.AsString())
                : [];

        Assert.Equal(
            new Dictionary<string, string?> { ["action"] = "ACTION_ADD_VIDEO", ["addedVideoId"] = "v1", ["dedupeOption"] = "DEDUPE_OPTION_SKIP" },
            ToMap(actions[0]));
        Assert.Equal(
            new Dictionary<string, string?> { ["action"] = "ACTION_REMOVE_VIDEO", ["setVideoId"] = "s2", ["removedVideoId"] = "v2" },
            ToMap(actions[1]));
        Assert.Equal(
            new Dictionary<string, string?> { ["action"] = "ACTION_MOVE_VIDEO_BEFORE", ["setVideoId"] = "s3", ["movedSetVideoIdSuccessor"] = "s4" },
            ToMap(actions[2]));
        Assert.Equal(
            new Dictionary<string, string?> { ["action"] = "ACTION_MOVE_VIDEO_BEFORE", ["setVideoId"] = "s5" },
            ToMap(actions[3]));
        Assert.Equal(
            new Dictionary<string, string?> { ["action"] = "ACTION_SET_PLAYLIST_NAME", ["playlistName"] = "New" },
            ToMap(actions[4]));
        Assert.Equal(
            new Dictionary<string, string?> { ["action"] = "ACTION_SET_PLAYLIST_DESCRIPTION", ["playlistDescription"] = "d" },
            ToMap(actions[5]));
        Assert.Equal(
            new Dictionary<string, string?> { ["action"] = "ACTION_SET_PLAYLIST_PRIVACY", ["playlistPrivacy"] = "PUBLIC" },
            ToMap(actions[6]));

        Assert.Equal(
            [
                new AddedPlaylistRow(VideoId.Create("PLACEHOLDER_V1"), "PLACEHOLDER_SET_1"),
                new AddedPlaylistRow(VideoId.Create("PLACEHOLDER_V2"), "PLACEHOLDER_SET_2"),
            ],
            rows);
    }

    [Fact]
    public async Task EditWithoutResultsReturnsNoRows()
    {
        Script script = new([Ok("{\"status\":\"STATUS_SUCCEEDED\"}")]);
        IReadOnlyList<AddedPlaylistRow> rows = await script.CreateClient(TestCredentials)
            .EditPlaylistAsync("PLabc", [new PlaylistEdit.Rename("x")], TestContext.Current.CancellationToken);
        Assert.Empty(rows);
    }

    [Fact]
    public async Task FailedEditStatusIsUnexpected()
    {
        Script script = new([Ok("{\"status\":\"STATUS_FAILED\"}")]);
        InnerTubeException ex = await Assert.ThrowsAsync<InnerTubeException>(
            () => script.CreateClient(TestCredentials).EditPlaylistAsync("PLabc", [new PlaylistEdit.Rename("x")], TestContext.Current.CancellationToken));
        Assert.Equal(InnerTubeErrorKind.UnexpectedResponse, ex.Kind);
    }

    public static TheoryData<PlaylistEdit[]> InvalidEditCases => new()
    {
        Array.Empty<PlaylistEdit>(),
        new PlaylistEdit[] { new PlaylistEdit.Rename("  ") },
        new PlaylistEdit[] { new PlaylistEdit.Rename(new string('a', 151)) },
        new PlaylistEdit[] { new PlaylistEdit.Remove(VideoId.Create("v"), string.Empty) },
        new PlaylistEdit[] { new PlaylistEdit.Move(string.Empty, null) },
        new PlaylistEdit[] { new PlaylistEdit.Move("s", string.Empty) },
    };

    [Theory]
    [MemberData(nameof(InvalidEditCases))]
    public async Task InvalidEditsSendNothing(PlaylistEdit[] edits)
    {
        Script script = new([Ok("{\"status\":\"STATUS_SUCCEEDED\"}")]);
        InnerTubeException ex = await Assert.ThrowsAsync<InnerTubeException>(
            () => script.CreateClient(TestCredentials).EditPlaylistAsync("PLabc", edits, TestContext.Current.CancellationToken));
        Assert.Equal(InnerTubeErrorKind.InvalidArgument, ex.Kind);
        Assert.Empty(script.Requests);
    }

    [Theory]
    [InlineData(true, "subscribe")]
    [InlineData(false, "unsubscribe")]
    public async Task SubscribeUsesChannelIdsArray(bool subscribed, string path)
    {
        Script script = new([Ok()]);
        await script.CreateClient(TestCredentials).SetSubscribedAsync(subscribed, ChannelId.Create("UCx"), TestContext.Current.CancellationToken);
        Assert.Equal($"/youtubei/v1/subscription/{path}", script.Requests[0].Uri?.AbsolutePath);
        Assert.Equal(["UCx"], Body(script.Requests[0]).Get("channelIds")?.AsArray().Select(static n => n.AsString()));
    }

    [Fact]
    public async Task FeedbackSendsTokens()
    {
        Script script = new([Step.Fixture("feedback")]);
        await script.CreateClient(TestCredentials)
            .SendFeedbackAsync(["PLACEHOLDER_FEEDBACK_1", "PLACEHOLDER_FEEDBACK_2"], pageId: null, TestContext.Current.CancellationToken);
        Assert.Equal("/youtubei/v1/feedback", script.Requests[0].Uri?.AbsolutePath);
        Assert.Equal(
            ["PLACEHOLDER_FEEDBACK_1", "PLACEHOLDER_FEEDBACK_2"],
            Body(script.Requests[0]).Get("feedbackTokens")?.AsArray().Select(static n => n.AsString()));
    }

    [Theory]
    [InlineData("{\"feedbackResponses\":[{\"isProcessed\":false}]}")]
    [InlineData("{\"feedbackResponses\":[]}")]
    [InlineData("{}")]
    public async Task UnprocessedFeedbackIsUnexpected(string json)
    {
        Script script = new([Ok(json)]);
        InnerTubeException ex = await Assert.ThrowsAsync<InnerTubeException>(
            () => script.CreateClient(TestCredentials).SendFeedbackAsync(["t"], pageId: null, TestContext.Current.CancellationToken));
        Assert.Equal(InnerTubeErrorKind.UnexpectedResponse, ex.Kind);
    }

    public static readonly TheoryData<string[]> InvalidFeedbackCases = new()
    {
        Array.Empty<string>(),
        new[] { "" },
        new[] { "t", "" },
    };

    [Theory]
    [MemberData(nameof(InvalidFeedbackCases))]
    public async Task InvalidFeedbackSendsNothing(string[] tokens)
    {
        Script script = new([Ok()]);
        InnerTubeException ex = await Assert.ThrowsAsync<InnerTubeException>(
            () => script.CreateClient(TestCredentials).SendFeedbackAsync(tokens, pageId: null, TestContext.Current.CancellationToken));
        Assert.Equal(InnerTubeErrorKind.InvalidArgument, ex.Kind);
        Assert.Empty(script.Requests);
    }

    [Theory]
    [InlineData(null, "123")]
    [InlineData("123", null)]
    [InlineData("123", "456")]
    public async Task FeedbackForAnotherIdentitySendsNothing(string? expected, string? current)
    {
        Script script = new([Ok()]);
        Credentials session = new(TestCredentials.Cookies, current);
        InnerTubeClient client = script.CreateClient(session);

        InnerTubeException feedbackEx = await Assert.ThrowsAsync<InnerTubeException>(
            () => client.SendFeedbackAsync(["t"], expected, TestContext.Current.CancellationToken));
        Assert.Equal(InnerTubeErrorKind.IdentityChanged, feedbackEx.Kind);
        Assert.Equal(RemoteFailure.IdentityChanged, feedbackEx.RemoteFailure);

        InnerTubeException rateEx = await Assert.ThrowsAsync<InnerTubeException>(
            () => client.RateVideoAsync(VideoId.Create("v"), Rating.Dislike, expected, TestContext.Current.CancellationToken));
        Assert.Equal(InnerTubeErrorKind.IdentityChanged, rateEx.Kind);

        Assert.Empty(script.Requests);
    }

    [Fact]
    public async Task FeedbackForTheCurrentChannelIsSent()
    {
        Script script = new([Step.Fixture("feedback")]);
        await script.CreateClient(new Credentials(TestCredentials.Cookies, "123"))
            .SendFeedbackAsync(["t"], pageId: "123", TestContext.Current.CancellationToken);
        Assert.Equal("123", script.Requests[0].Headers["X-Goog-PageId"].Single());
    }

    [Fact]
    public async Task ARatingForTheCurrentChannelIsSent()
    {
        Script script = new([Ok()]);
        await script.CreateClient(new Credentials(TestCredentials.Cookies, "123"))
            .RateVideoAsync(VideoId.Create("v"), Rating.Like, pageId: "123", TestContext.Current.CancellationToken);
        Assert.Equal("123", script.Requests[0].Headers["X-Goog-PageId"].Single());
    }

    // Video and channel ids are typed, so only a playlist id can still arrive empty.
    [Fact]
    public async Task EmptyPlaylistIdsAreInvalid()
    {
        Script script = new([Ok()]);
        InnerTubeClient client = script.CreateClient(TestCredentials);

        InnerTubeException rateEx = await Assert.ThrowsAsync<InnerTubeException>(
            () => client.RatePlaylistAsync(string.Empty, Rating.Like, TestContext.Current.CancellationToken));
        Assert.Equal(InnerTubeErrorKind.InvalidArgument, rateEx.Kind);

        InnerTubeException deleteEx = await Assert.ThrowsAsync<InnerTubeException>(
            () => client.DeletePlaylistAsync("VL", TestContext.Current.CancellationToken));
        Assert.Equal(InnerTubeErrorKind.InvalidArgument, deleteEx.Kind);

        Assert.Empty(script.Requests);
    }

    [Fact]
    public async Task UnauthorizedAndMissingSAPISID()
    {
        Script script = new([Step.Status(401, "{}")]);
        InnerTubeException unauth = await Assert.ThrowsAsync<InnerTubeException>(
            () => script.CreateClient(TestCredentials).RateVideoAsync(VideoId.Create("v"), Rating.Like, TestContext.Current.CancellationToken));
        Assert.Equal(InnerTubeErrorKind.Unauthorized, unauth.Kind);

        Credentials noCookie = new(default);
        Script silent = new([Ok()]);
        InnerTubeException missing = await Assert.ThrowsAsync<InnerTubeException>(
            () => silent.CreateClient(noCookie).RateVideoAsync(VideoId.Create("v"), Rating.Like, TestContext.Current.CancellationToken));
        Assert.Equal(InnerTubeErrorKind.MissingSapisid, missing.Kind);
        Assert.Empty(silent.Requests);
    }

    private static Func<Task>[] EveryMutation(InnerTubeClient client) =>
    [
        () => client.RateVideoAsync(VideoId.Create("v"), Rating.Like, TestContext.Current.CancellationToken),
        () => client.RatePlaylistAsync("PLa", Rating.Like, TestContext.Current.CancellationToken),
        async () => _ = await client.CreatePlaylistAsync("t", cancellationToken: TestContext.Current.CancellationToken),
        () => client.DeletePlaylistAsync("PLa", TestContext.Current.CancellationToken),
        () => client.EditPlaylistAsync("PLa", [new PlaylistEdit.Rename("t")], TestContext.Current.CancellationToken),
        () => client.SetSubscribedAsync(true, ChannelId.Create("UCx"), TestContext.Current.CancellationToken),
        () => client.SendFeedbackAsync(["t"], pageId: null, TestContext.Current.CancellationToken),
    ];

    [Fact]
    public async Task AGuestNeverSendsARequest()
    {
        Script script = new([Ok()]);
        foreach (Func<Task> call in EveryMutation(script.CreateClient()))
        {
            InnerTubeException ex = await Assert.ThrowsAsync<InnerTubeException>(call);
            Assert.Equal(InnerTubeErrorKind.SignInRequired, ex.Kind);
        }

        Assert.Empty(script.Requests);
    }

    [Fact]
    public async Task MutationsAreNeverRetriedOn503()
    {
        await AssertNeverRetried(Step.Status(503, "{}"));
    }

    [Fact]
    public async Task MutationsAreNeverRetriedOnTimeout()
    {
        await AssertNeverRetried(Step.Fail(new TimeoutException("timed out")));
    }

    private static async Task AssertNeverRetried(Step failure)
    {
        for (int index = 0; index < 7; index++)
        {
            Script script = new([failure, Ok("{\"status\":\"STATUS_SUCCEEDED\",\"playlistId\":\"PLa\"}")]);
            Func<Task> call = EveryMutation(script.CreateClient(TestCredentials))[index];
            InnerTubeException ex = await Assert.ThrowsAsync<InnerTubeException>(call);
            Assert.True(ex.RemoteFailure.IsOutcomeUnknown());
            Assert.Single(script.Requests);
        }
    }
}
