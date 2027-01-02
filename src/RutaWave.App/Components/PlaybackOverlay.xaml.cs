using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace RutaWave.App.Components;

/// <summary>Covers a row's thumbnail: a play button on hover, a ring while the track starts, the animated mark while it plays.</summary>
public sealed partial class PlaybackOverlay : UserControl
{
    public PlaybackOverlay() => InitializeComponent();

    public event EventHandler? PlayRequested;

    /// <param name="hidesContent">Over a cover the scrim is enough; over a number the number has to be hidden.</param>
    public void Show(PlaybackOverlayKind kind, bool isPaused, bool hidesContent = false)
    {
        Cover.Visibility = VisibleIf(hidesContent);
        Visibility = VisibleIf(kind != PlaybackOverlayKind.None);
        PlayButton.Visibility = VisibleIf(kind == PlaybackOverlayKind.Play);
        Ring.IsActive = kind == PlaybackOverlayKind.Loading;
        Glyph.Visibility = VisibleIf(kind == PlaybackOverlayKind.Playing);
        Glyph.IsPaused = isPaused || kind != PlaybackOverlayKind.Playing;
    }

    private static Visibility VisibleIf(bool condition) => condition ? Visibility.Visible : Visibility.Collapsed;

    private void OnPlayClick(object sender, RoutedEventArgs e) => PlayRequested?.Invoke(this, EventArgs.Empty);
}
