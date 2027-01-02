using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace RutaWave.App.Theme;

/// <summary>Typed access to the merged theme dictionaries for views built in code.</summary>
internal static class AppResources
{
    public static T Get<T>(string key) => (T)Application.Current.Resources[key];

    public static Style Style(string key) => Get<Style>(key);

    /// <summary>For a colour that comes with the content, such as the edge of a mood tile.</summary>
    public static SolidColorBrush ContentBrush(uint argb) =>
        new(Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));
}
