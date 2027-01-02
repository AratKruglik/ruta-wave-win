using System.Diagnostics;
using Microsoft.UI.Xaml;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace RutaWave.App;

public partial class App : Application
{
    public const string AppUserModelId = "dev.kruhlyk.rutawave";

    private MainWindow? _window;
#if DEBUG
    private readonly bool _openThemeGallery;
    private readonly bool _openComponentGallery;
#endif

    public App()
    {
        HRESULT result = PInvoke.SetCurrentProcessExplicitAppUserModelID(AppUserModelId);
        if (result.Failed)
        {
            Debug.Fail($"SetCurrentProcessExplicitAppUserModelID failed: 0x{result.Value:X8}");
        }

        InitializeComponent();
    }

#if DEBUG
    public App(bool openThemeGallery, bool openComponentGallery)
        : this()
    {
        _openThemeGallery = openThemeGallery;
        _openComponentGallery = openComponentGallery;
    }
#endif

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _window = new MainWindow();
        _window.Activate();
#if DEBUG
        if (_openThemeGallery)
        {
            _window.OpenThemeGallery();
        }

        if (_openComponentGallery)
        {
            _window.OpenComponentGallery();
        }
#endif
    }
}
