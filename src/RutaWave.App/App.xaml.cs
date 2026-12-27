using System.Diagnostics;
using Microsoft.UI.Xaml;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace RutaWave.App;

public partial class App : Application
{
    public const string AppUserModelId = "dev.kruhlyk.rutawave";

    private MainWindow? _window;

    public App()
    {
        HRESULT result = PInvoke.SetCurrentProcessExplicitAppUserModelID(AppUserModelId);
        if (result.Failed)
        {
            Debug.Fail($"SetCurrentProcessExplicitAppUserModelID failed: 0x{result.Value:X8}");
        }

        InitializeComponent();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _window = new MainWindow();
        _window.Activate();
    }
}
