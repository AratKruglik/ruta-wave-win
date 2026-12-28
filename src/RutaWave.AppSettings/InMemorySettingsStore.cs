using System.Text.Json;

namespace RutaWave.AppSettings;

/// <summary>
/// In-memory <see cref="ISettingsStore"/> used by tests and before the JSON file store lands.
/// </summary>
public sealed class InMemorySettingsStore : ISettingsStore
{
    private readonly Dictionary<string, JsonElement> _values = new(StringComparer.Ordinal);

    public event EventHandler<string>? Changed;

    public JsonElement? Get(string key)
    {
        lock (_values)
        {
            return _values.TryGetValue(key, out JsonElement value) ? value : null;
        }
    }

    public void Set(string key, JsonElement? value)
    {
        lock (_values)
        {
            if (value is null)
            {
                if (!_values.Remove(key))
                {
                    return;
                }
            }
            else
            {
                _values[key] = value.Value.Clone();
            }
        }

        Changed?.Invoke(this, key);
    }
}
