using System.Text;
using System.Text.Json.Nodes;
using Xunit;

namespace RutaWave.InnerTube.Tests;

public class JsonResponseTests
{
    [Fact]
    public void ResponseDecodesPlainJson()
    {
        JsonNode node = InnerTubeJson.ParseResponse("""{"a":1}"""u8);
        Assert.Equal(1, node["a"]?.GetValue<int>());
    }

    [Fact]
    public void ResponseStripsXssiPrefix()
    {
        JsonNode node = InnerTubeJson.ParseResponse(")]}'\n{\"a\":1}"u8);
        Assert.Equal(1, node["a"]?.GetValue<int>());
    }

    [Theory]
    [InlineData("garbage")]
    [InlineData(")]}'garbage")]
    [InlineData("")]
    public void ResponseRejectsGarbage(string raw)
    {
        InnerTubeException ex = Assert.Throws<InnerTubeException>(() =>
            InnerTubeJson.ParseResponse(Encoding.UTF8.GetBytes(raw)));
        Assert.Equal(InnerTubeErrorKind.UnexpectedResponse, ex.Kind);
    }

    [Fact]
    public void TextJoinsAllRuns()
    {
        Assert.Equal("Song • Artist", InnerTubeJson.Text(JsonNode.Parse("""{"runs":[{"text":"Song"},{"text":" • "},{"text":"Artist"}]}""")));
        Assert.Equal("plain", InnerTubeJson.Text(JsonNode.Parse("""{"simpleText":"plain"}""")));
    }

    [Fact]
    public void TextOfEmptyRunsIsNull()
    {
        Assert.Null(InnerTubeJson.Text(JsonNode.Parse("""{"runs":[]}""")));
        Assert.Null(InnerTubeJson.Text(JsonNode.Parse("""{"runs":[{"text":""}]}""")));
    }
}
