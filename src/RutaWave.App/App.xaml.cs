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
    public App(bool openThemeGallery)
        : this()
    {
        _openThemeGallery = openThemeGallery;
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
#endif
    }
}
