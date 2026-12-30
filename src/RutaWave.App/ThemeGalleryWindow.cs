#if DEBUG
using System.Runtime.InteropServices;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Graphics;

namespace RutaWave.App;

/// <summary>Debug-only window hosting <see cref="ThemeGalleryPage"/> for visual &amp; accessibility checks.</summary>
internal sealed class ThemeGalleryWindow : Window
{
    private const int DefaultWidth = 1280;
    private const int DefaultHeight = 800;
    private const double DefaultDpi = 96;

    private bool _isMainWindowClosing;

    public ThemeGalleryWindow(AppWindow mainWindow)
    {
        Title = "Theme gallery";
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "RutaWave.ico"));
        AppWindow.TitleBar.PreferredTheme = TitleBarTheme.Dark;

        double scale = GetDpiForWindow(Win32Interop.GetWindowFromWindowId(AppWindow.Id)) / DefaultDpi;
        AppWindow.Resize(new SizeInt32((int)(DefaultWidth * scale), (int)(DefaultHeight * scale)));

        Content = new ThemeGalleryPage();

        Closed += (_, _) =>
        {
            if (!_isMainWindowClosing && !mainWindow.IsVisible)
            {
                mainWindow.Show();
            }
        };
    }

    public void CloseWithMainWindow()
    {
        _isMainWindowClosing = true;
        Close();
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(nint hwnd);
}
#endif
