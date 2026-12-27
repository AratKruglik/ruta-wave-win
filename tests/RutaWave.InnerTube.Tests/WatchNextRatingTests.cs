using System.Text.Json.Nodes;
using RutaWave.InnerTube.Tests.Support;
using RutaWave.Music.Catalog;
using Xunit;

namespace RutaWave.InnerTube.Tests;

public sealed class WatchNextRatingTests
{
    private static void EditingLikeButton(Action<JsonObject> edit, JsonNode node)
    {
        if (node is JsonObject obj)
        {
            if (obj["likeButtonRenderer"] is JsonObject renderer)
            {
                edit(renderer);
            }

            foreach (KeyValuePair<string, JsonNode?> kvp in obj)
            {
                if (kvp.Value is not null)
                {
                    EditingLikeButton(edit, kvp.Value);
                }
            }
        }
        else if (node is JsonArray array)
        {
            foreach (JsonNode? item in array)
            {
                if (item is not null)
                {
                    EditingLikeButton(edit, item);
                }
            }
        }
    }

    [Theory]
    [InlineData("next-album")]
    [InlineData("next-radio")]
    [InlineData("next-no-lyrics")]
    public void OverlayStatusIsParsed(string name)
    {
        Assert.Equal(Rating.Indifferent, WatchNextParser.Parse(Fixture.Json(name)).Rating);
    }

    [Fact]
    public void LikedOverlayParsesAsLike()
    {
        JsonNode root = Fixture.Json("next-radio");
        EditingLikeButton(r => r["likeStatus"] = "LIKE", root);
        Assert.Equal(Rating.Like, WatchNextParser.Parse(root).Rating);
    }

    [Fact]
    public void RatingNamesTheServedVideo()
    {
        JsonNode json = Fixture.Json("next-radio");
        string? served = json.Get("currentVideoEndpoint").Get("watchEndpoint").Get("videoId").AsString();
        Assert.Equal(served, WatchNextParser.Parse(json).RatedVideoId?.RawValue);
    }

    [Fact]
    public void DislikedOverlayParsesAsDislike()
    {
        JsonNode root = Fixture.Json("next-radio");
        EditingLikeButton(r => r["likeStatus"] = "DISLIKE", root);
        Assert.Equal(Rating.Dislike, WatchNextParser.Parse(root).Rating);
    }

    [Fact]
    public void OverlayForAnotherVideoIsNotTaggedToTheTrack()
    {
        JsonNode root = Fixture.Json("next-radio");
        EditingLikeButton(r =>
        {
            r["likeStatus"] = "LIKE";
            r["target"] = new JsonObject { ["videoId"] = "someOtherVideo" };
        }, root);
        Assert.Null(WatchNextParser.Parse(root).Rating);
    }

    [Fact]
    public void MissingOverlayParsesAsNil()
    {
        JsonNode root = Fixture.Json("next-radio");
        EditingLikeButton(r => r.Remove("likeStatus"), root);
        Assert.Null(WatchNextParser.Parse(root).Rating);
    }
}
