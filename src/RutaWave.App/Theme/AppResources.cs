using Microsoft.UI.Xaml;

namespace RutaWave.App.Theme;

/// <summary>Typed access to the merged theme dictionaries for views built in code.</summary>
internal static class AppResources
{
    public static T Get<T>(string key) => (T)Application.Current.Resources[key];

    public static Style Style(string key) => Get<Style>(key);
}
