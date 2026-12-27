using System.Diagnostics;
using System.Text.Json.Nodes;

namespace RutaWave.InnerTube;

/// <summary>
/// Tolerant block parsing: skips unknown renderers and logs only the renderer key name, never a value.
/// </summary>
internal static class Blocks
{
    private static readonly AsyncLocal<Action<string>?> CurrentSink = new();

    internal static void Log(string message)
    {
        Action<string>? sink = CurrentSink.Value;
        if (sink is not null)
        {
            sink(message);
        }
        else
        {
            Trace.TraceInformation($"[RutaWave.InnerTube.Parser] {message}");
        }
    }

    /// <summary>Redirects parser log messages on the current async flow until disposed (used by tests).</summary>
    internal static IDisposable CaptureLog(Action<string> handler)
    {
        Action<string>? previous = CurrentSink.Value;
        CurrentSink.Value = handler;
        return new LogScope(previous);
    }

    internal static List<T> ParseBlocks<T>(JsonArray? blocks, Func<JsonNode, T?> transform)
        where T : class
    {
        List<T> results = [];
        if (blocks is null)
        {
            return results;
        }

        foreach (JsonNode? block in blocks)
        {
            if (block is null)
            {
                continue;
            }

            T? parsed = transform(block);
            if (parsed is not null)
            {
                results.Add(parsed);
            }
            else if (block.Get("continuationItemRenderer") is null)
            {
                Log($"Skipped block {BlockKey(block)}");
            }
        }

        return results;
    }

    internal static List<T> ParseBlocks<T>(IReadOnlyList<JsonNode> blocks, Func<JsonNode, T?> transform)
        where T : class
    {
        List<T> results = [];
        foreach (JsonNode block in blocks)
        {
            T? parsed = transform(block);
            if (parsed is not null)
            {
                results.Add(parsed);
            }
            else if (block.Get("continuationItemRenderer") is null)
            {
                Log($"Skipped block {BlockKey(block)}");
            }
        }

        return results;
    }

    internal static void VisitBlocks(JsonArray? blocks, Func<JsonNode, bool> transform)
    {
        if (blocks is null)
        {
            return;
        }

        foreach (JsonNode? block in blocks)
        {
            if (block is null)
            {
                continue;
            }

            if (!transform(block) && block.Get("continuationItemRenderer") is null)
            {
                Log($"Skipped block {BlockKey(block)}");
            }
        }
    }

    // Only the renderer name is ever logged, never a value.
    internal static string BlockKey(JsonNode block)
    {
        if (block is not JsonObject obj || obj.Count == 0)
        {
            return "non-object";
        }

        string? minKey = null;
        foreach (string key in obj.Select(static pair => pair.Key))
        {
            if (minKey is null || string.CompareOrdinal(key, minKey) < 0)
            {
                minKey = key;
            }
        }

        if (minKey is null)
        {
            return "non-object";
        }

        return minKey.Length > 64 ? minKey[..64] : minKey;
    }

    private sealed class LogScope(Action<string>? previous) : IDisposable
    {
        public void Dispose() => CurrentSink.Value = previous;
    }
}
