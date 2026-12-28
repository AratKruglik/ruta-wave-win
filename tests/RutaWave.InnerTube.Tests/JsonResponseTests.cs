using System.Text;
using System.Text.Json.Nodes;
using Xunit;

namespace RutaWave.InnerTube.Tests;

public class JsonResponseTests
{
    [Fact]
    public void NavigatesNestedObjectsAndArrays()
    {
        JsonNode? value = JsonNode.Parse("""{"a":{"b":[{"c":"x"},{"c":"y"}]}}""");
        Assert.Equal("y", value.Get("a").Get("b").At(1).Get("c").AsString());
        Assert.Equal(2, value.Get("a").Get("b").AsArrayOrNull()?.Count);
    }

    [Fact]
    public void DecodesScalars()
    {
        JsonNode? value = JsonNode.Parse("""{"t":true,"f":false,"zero":0,"one":1,"frac":1.5,"n":null}""");
        Assert.True(value.Get("t").AsBool());
        Assert.False(value.Get("f").AsBool());
        Assert.Equal(0, value.Get("zero").AsDouble());
        Assert.Equal(1, value.Get("one").AsDouble());
        Assert.Equal(1.5, value.Get("frac").AsDouble());
        Assert.True(value!.AsObject().ContainsKey("n"));
        Assert.Null(value.Get("n"));
    }

    [Fact]
    public void MissingOrWrongTypeAccessGivesNull()
    {
        JsonNode? value = JsonNode.Parse("""{"a":[1],"o":{}}""");
        Assert.Null(value.Get("missing"));
        Assert.Null(value.Get("a").At(5));
        Assert.Null(value.Get("a").Get("k"));
        Assert.Null(value.Get("o").At(0));
        Assert.Null(value.Get("a").AsString());
    }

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
