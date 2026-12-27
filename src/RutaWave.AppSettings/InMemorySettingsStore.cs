using System.Text.Json;

namespace RutaWave.AppSettings;

/// <summary>
/// In-memory <see cref="ISettingsStore"/> used by tests and before the JSON file store lands.
/// </summary>
public sealed class InMemorySettingsStore : ISettingsStore
{
    private readonly Dictionary<string, JsonElement> _values = new(StringComparer.Ordinal);

    public event EventHandler<string>? Changed;

    public JsonElement? Get(string key) =>
        _values.TryGetValue(key, out JsonElement value) ? value : null;

    public void Set(string key, JsonElement? value)
    {
        if (value is null)
        {
            if (_values.Remove(key))
            {
                Changed?.Invoke(this, key);
            }

            return;
        }

        _values[key] = value.Value.Clone();
        Changed?.Invoke(this, key);
    }
}
