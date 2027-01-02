using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using RutaWave.App.Platform;
using Velopack;
using WinRT;

namespace RutaWave.App;

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        VelopackApp.Build().Run();

#if DEBUG
        bool openThemeGallery = false;
        bool openComponentGallery = false;
        foreach (string arg in args)
        {
            if (string.Equals(arg, "--theme-gallery", StringComparison.OrdinalIgnoreCase))
            {
                openThemeGallery = true;
            }
            else if (string.Equals(arg, "--component-gallery", StringComparison.OrdinalIgnoreCase))
            {
                openComponentGallery = true;
            }
            else if (string.Equals(arg, "--opaque-glass", StringComparison.OrdinalIgnoreCase))
            {
                Theme.TransparencyState.SetOpaqueOverride(true);
            }
        }
#endif

        ComWrappersSupport.InitializeComWrappers();
        Application.Start(p =>
        {
            UiSynchronizationContext context = new(DispatcherQueue.GetForCurrentThread());
            SynchronizationContext.SetSynchronizationContext(context);
#if DEBUG
            _ = new App(openThemeGallery, openComponentGallery);
#else
            _ = new App();
#endif
        });
    }
}
