using System.Text.Json.Nodes;
using Xunit;

namespace RutaWave.InnerTube.Tests;

public class PageTests
{
    private const string ContinuationItem =
        """{"continuationItemRenderer":{"continuationEndpoint":{"continuationCommand":{"token":"tok2"}}}}""";

    [Fact]
    public void OlderContinuationShape()
    {
        JsonNode? shelf = JsonNode.Parse("""{"continuations":[{"nextContinuationData":{"continuation":"tok1"}}]}""");
        Assert.Equal("tok1", shelf.NextContinuation());
    }

    [Fact]
    public void NewerContinuationShapeOnObjectAndArray()
    {
        Assert.Equal("tok2", JsonNode.Parse($$"""{"contents":[{"a":1},{{ContinuationItem}}]}""").NextContinuation());
        Assert.Equal("tok2", JsonNode.Parse($$"""[{"a":1},{{ContinuationItem}}]""").NextContinuation());
    }

    [Fact]
    public void NoOrEmptyContinuation()
    {
        Assert.Null(JsonNode.Parse("""{"contents":[{"a":1}]}""").NextContinuation());
        Assert.Null(JsonNode.Parse("""{"continuations":[{"nextContinuationData":{"continuation":""}}]}""").NextContinuation());
    }

    [Fact]
    public void ParseBlocksKeepsOrderAndDropsNull()
    {
        JsonArray? blocks = JsonNode.Parse("""[{"known":"a"},{"unknown":"x"},{"known":"b"}]""").AsArrayOrNull();
        List<string> parsed = Blocks.ParseBlocks(blocks, static block => block.Get("known").AsString());
        Assert.Equal(["a", "b"], parsed);
    }

    [Fact]
    public void BlockKeyNeverIncludesValues()
    {
        JsonNode block = JsonNode.Parse("""{"someRenderer":{"cookie":"SAPISID=secret","token":"tok"}}""")!;
        Assert.Equal("someRenderer", Blocks.BlockKey(block));
        Assert.Equal("non-object", Blocks.BlockKey(JsonValue.Create("x")));
        Assert.Equal(64, Blocks.BlockKey(new JsonObject { [new string('k', 100)] = null }).Length);
    }
}
