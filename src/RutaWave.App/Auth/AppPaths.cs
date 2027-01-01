namespace RutaWave.App.Auth;

/// <summary>
/// Per-user storage locations under <c>%LOCALAPPDATA%\RutaWave</c>.
/// </summary>
internal static class AppPaths
{
    public static string DataDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "RutaWave");

    public static string SettingsFilePath { get; } = Path.Combine(DataDirectory, "settings.json");

    public static string SessionFilePath { get; } = Path.Combine(DataDirectory, "session.bin");

    public static string WebView2UserDataFolder { get; } = Path.Combine(DataDirectory, "WebView2");
}
