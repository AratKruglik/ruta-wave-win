#if DEBUG
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using RutaWave.Presentation.Localization;

namespace RutaWave.App.Gallery;

/// <summary>Debug-only window hosting <see cref="ComponentGalleryPage"/>.</summary>
internal sealed partial class ComponentGalleryWindow : Window
{
    public ComponentGalleryWindow(IStrings strings)
    {
        Title = "Component gallery";
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "RutaWave.ico"));
        AppWindow.TitleBar.PreferredTheme = TitleBarTheme.Dark;
        Content = new ComponentGalleryPage(strings);
    }
}
#endif
