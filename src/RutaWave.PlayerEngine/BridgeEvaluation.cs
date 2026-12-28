using System.Text.Json;

namespace RutaWave.PlayerEngine;

/// <summary>The DevTools <c>Runtime.evaluate</c> call that runs a bridge action and awaits its promise.</summary>
public static class BridgeEvaluation
{
    public static string Request(string action, string argsJson) =>
        BridgeJson.Write(writer =>
        {
            writer.WriteStartObject();
            writer.WriteString("expression", $"window.__bridge.run(\"{JsonEncodedText.Encode(action)}\", {argsJson})");
            writer.WriteBoolean("awaitPromise", true);
            writer.WriteBoolean("returnByValue", true);
            writer.WriteEndObject();
        });

    /// <summary>A page without the bridge answers with <c>exceptionDetails</c>, which counts as a refusal.</summary>
    public static bool IsAccepted(string responseJson)
    {
        using JsonDocument document = JsonDocument.Parse(responseJson);
        return document.RootElement.TryGetProperty("result", out JsonElement result)
            && result.TryGetProperty("value", out JsonElement value)
            && value.ValueKind is JsonValueKind.True;
    }
}
