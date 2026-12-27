using RutaWave.Auth;

namespace RutaWave.App.Auth;

/// <summary>
/// Temporary in-memory channel store used until the JSON settings store (row 4.4 / AppSettings) lands.
/// </summary>
internal sealed class InMemorySelectedChannelStore : ISelectedChannelStore
{
    private string? _value;

    public string? Read() => _value;

    public void Write(string value) => _value = value;

    public void Delete() => _value = null;
}
