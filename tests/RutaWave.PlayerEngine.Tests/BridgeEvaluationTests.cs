using System.Text.Json;
using Xunit;

namespace RutaWave.PlayerEngine.Tests;

public class BridgeEvaluationTests
{
    [Fact]
    public void RequestRunsTheBridgeAndAwaitsItsValue()
    {
        using JsonDocument request = JsonDocument.Parse(BridgeEvaluation.Request("seek", "[30]"));
        JsonElement root = request.RootElement;

        Assert.Equal("window.__bridge.run(\"seek\", [30])", root.GetProperty("expression").GetString());
        Assert.True(root.GetProperty("awaitPromise").GetBoolean());
        Assert.True(root.GetProperty("returnByValue").GetBoolean());
    }

    [Fact]
    public void QuotesInArgumentsStayInsideTheExpression()
    {
        const string ArgsJson = """["a\"b\\c"]""";
        using JsonDocument request = JsonDocument.Parse(BridgeEvaluation.Request("enqueue", ArgsJson));

        Assert.Equal(
            $"window.__bridge.run(\"enqueue\", {ArgsJson})",
            request.RootElement.GetProperty("expression").GetString());
    }

    [Fact]
    public void TrueValueIsAccepted()
    {
        Assert.True(BridgeEvaluation.IsAccepted("""{"result":{"type":"boolean","value":true}}"""));
    }

    [Theory]
    [InlineData("""{"result":{"type":"boolean","value":false}}""")]
    [InlineData("""{"result":{"type":"object","subtype":"promise","className":"Promise"}}""")]
    [InlineData("""{"result":{"type":"object","subtype":"error"},"exceptionDetails":{"text":"Uncaught"}}""")]
    public void AnythingElseIsRefused(string response)
    {
        Assert.False(BridgeEvaluation.IsAccepted(response));
    }
}
