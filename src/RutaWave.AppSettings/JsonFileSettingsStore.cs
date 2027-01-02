using System.Text.Encodings.Web;
using System.Text.Json;

namespace RutaWave.AppSettings;

/// <summary>
/// The settings file (ADR 0004): one flat JSON object, written atomically a moment after a change.
/// An unreadable file is kept beside as <c>.bad</c> and the defaults apply.
/// </summary>
public sealed class JsonFileSettingsStore : ISettingsStore, IDisposable
{
    public static readonly TimeSpan WriteDelay = TimeSpan.FromMilliseconds(500);

    // The file is never put into HTML, so Cyrillic needs no escapes.
    private static readonly JsonWriterOptions WriterOptions = new() { Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly string _path;
    private readonly ITimer _timer;
    private readonly Lock _valuesLock = new();
    private readonly Lock _fileLock = new();
    private readonly Dictionary<string, JsonElement> _values;
    private bool _isDirty;
    private bool _isWriteScheduled;

    public JsonFileSettingsStore(string path, TimeProvider? timeProvider = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _path = path;
        _values = Load(path);
        _timer = (timeProvider ?? TimeProvider.System).CreateTimer(_ => Flush(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    public event EventHandler<string>? Changed;

    public JsonElement? Get(string key)
    {
        lock (_valuesLock)
        {
            return _values.TryGetValue(key, out JsonElement value) ? value : null;
        }
    }

    public void Set(string key, JsonElement? value)
    {
        lock (_valuesLock)
        {
            if (value is { } element)
            {
                _values[key] = element.Clone();
            }
            else if (!_values.Remove(key))
            {
                return;
            }

            _isDirty = true;
            // Not pushed back by later changes: a window being dragged must not hold the write off forever.
            if (!_isWriteScheduled)
            {
                _isWriteScheduled = true;
                _timer.Change(WriteDelay, Timeout.InfiniteTimeSpan);
            }
        }

        Changed?.Invoke(this, key);
    }

    /// <summary>Writes pending changes now. After a failure they stay pending until the next change or flush.</summary>
    public void Flush()
    {
        lock (_fileLock)
        {
            byte[] json;
            lock (_valuesLock)
            {
                _isWriteScheduled = false;
                if (!_isDirty)
                {
                    return;
                }

                json = Serialize();
                _isDirty = false;
            }

            if (!TryWrite(json))
            {
                lock (_valuesLock)
                {
                    _isDirty = true;
                }
            }
        }
    }

    public void Dispose()
    {
        _timer.Dispose();
        Flush();
    }

    private byte[] Serialize()
    {
        using MemoryStream stream = new();
        using (Utf8JsonWriter writer = new(stream, WriterOptions))
        {
            writer.WriteStartObject();
            foreach ((string key, JsonElement value) in _values.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                writer.WritePropertyName(key);
                value.WriteTo(writer);
            }

            writer.WriteEndObject();
        }

        return stream.ToArray();
    }

    private bool TryWrite(byte[] json)
    {
        string tempPath = $"{_path}.{Guid.NewGuid():N}.tmp";
        try
        {
            if (Path.GetDirectoryName(_path) is { Length: > 0 } directory)
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllBytes(tempPath, json);
            File.Move(tempPath, _path, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            TryDelete(tempPath);
            return false;
        }
    }

    private static Dictionary<string, JsonElement> Load(string path)
    {
        Dictionary<string, JsonElement> values = new(StringComparer.Ordinal);
        try
        {
            using JsonDocument document = JsonDocument.Parse(File.ReadAllBytes(path));
            if (document.RootElement.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty property in document.RootElement.EnumerateObject())
                {
                    values[property.Name] = property.Value.Clone();
                }

                return values;
            }
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return values;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            values.Clear();
        }

        try
        {
            File.Move(path, path + ".bad", overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Only a diagnosis copy; the defaults apply either way.
        }

        return values;
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort after a failed write.
        }
    }
}
