using RutaWave.AppSettings;
using RutaWave.Auth;

namespace RutaWave.Presentation.Account;

/// <summary>Keeps the selected channel in the settings file.</summary>
public sealed class PreferencesChannelStore(Preferences preferences) : ISelectedChannelStore
{
    public string? Read() => preferences.SelectedChannel;

    public void Write(string value) => preferences.SelectedChannel = value;

    public void Delete() => preferences.SelectedChannel = null;
}
