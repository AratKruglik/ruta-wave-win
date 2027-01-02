using Microsoft.UI.Xaml.Controls;
using RutaWave.App.Components;
using RutaWave.AppSettings;
using RutaWave.Presentation.Navigation;
using RutaWave.Presentation.NowPlaying;
using RutaWave.Presentation.Shell;

namespace RutaWave.App.Entity;

/// <summary>What the entity pages use of the window.</summary>
/// <param name="ShowDialog">Shows the dialog once no other one is open.</param>
/// <param name="Share">Opens the Windows share dialog: a title and the address.</param>
internal sealed record PageContext(
    IItemHost Items,
    NowPlayingViewModel NowPlaying,
    NavigationModel Navigation,
    ToastCenter Toasts,
    Func<Func<ContentDialog>, Task<ContentDialogResult>> ShowDialog,
    Action<string, Uri> Share,
    Preferences Preferences);
