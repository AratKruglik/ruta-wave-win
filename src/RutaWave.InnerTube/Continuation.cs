using System.Text.Json.Nodes;

namespace RutaWave.InnerTube;

/// <summary>
/// Continuation token extraction across the three InnerTube response shapes.
/// </summary>
internal static class Continuation
{
    /// <summary>
    /// Called on a list container: a shelf renderer object or the <c>contents</c> array itself.
    /// </summary>
    internal static string? NextContinuation(this JsonNode? node)
    {
        if (node is null)
        {
            return null;
        }

        string? older = node.Get("continuations").At(0).Get("nextContinuationData").Get("continuation").AsString();
        if (!string.IsNullOrEmpty(older))
        {
            return older;
        }

        string? radio = node.Get("continuations").At(0).Get("nextRadioContinuationData").Get("continuation").AsString();
        if (!string.IsNullOrEmpty(radio))
        {
            return radio;
        }

        JsonArray? list = node.Get("contents") as JsonArray ?? node as JsonArray;
        string? newer = list is { Count: > 0 }
            ? list[^1].Get("continuationItemRenderer").Get("continuationEndpoint").Get("continuationCommand").Get("token").AsString()
            : null;
        return !string.IsNullOrEmpty(newer) ? newer : null;
    }
}
