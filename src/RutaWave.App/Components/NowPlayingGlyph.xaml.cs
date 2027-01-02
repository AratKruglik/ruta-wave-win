using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;
using RutaWave.App.Theme;
using RutaWave.Presentation.Theme;

namespace RutaWave.App.Components;

/// <summary>The animated "playing" mark. It stops and dims while paused, and stands still when Windows animations are off.</summary>
public sealed partial class NowPlayingGlyph : UserControl
{
    private bool _isLoaded;

    public NowPlayingGlyph()
    {
        InitializeComponent();
        foreach (Timeline bar in Bars.Children)
        {
            bar.Duration = new Duration(TimeSpan.FromSeconds(MotionTokens.PlayingBarSeconds));
        }

        Loaded += (_, _) => SetLoaded(true);
        Unloaded += (_, _) => SetLoaded(false);
    }

    public bool IsPaused
    {
        get;
        set
        {
            if (field != value)
            {
                field = value;
                Update();
            }
        }
    }

    private void SetLoaded(bool isLoaded)
    {
        _isLoaded = isLoaded;
        Update();
    }

    private void Update()
    {
        bool isStill = IsPaused || !MotionHelper.AreAnimationsEnabled;
        Opacity = isStill ? AppResources.Get<double>("PausedGlyphOpacity") : 1;
        if (_isLoaded && !isStill)
        {
            Bars.Begin();
        }
        else
        {
            Bars.Stop();
        }
    }
}
