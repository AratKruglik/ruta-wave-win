using System.Text.Json;

namespace RutaWave.AppSettings;

/// <summary>
/// Untyped JSON key-value store backing <see cref="Preferences"/>.
/// </summary>
public interface ISettingsStore
{
    /// <summary>Raised with the affected key whenever a value is written or removed.</summary>
    event EventHandler<string>? Changed;

#pragma warning disable CA1716 // Simple key-value store API matching issue #13.
    /// <summary>Returns the stored JSON value for <paramref name="key"/>, or <see langword="null"/> when absent.</summary>
    JsonElement? Get(string key);

    /// <summary>Writes <paramref name="value"/> for <paramref name="key"/>, or removes the key when <paramref name="value"/> is <see langword="null"/>.</summary>
    void Set(string key, JsonElement? value);
#pragma warning restore CA1716
}
