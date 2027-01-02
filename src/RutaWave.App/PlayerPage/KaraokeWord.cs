using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using RutaWave.App.Theme;
using RutaWave.Music.Lyrics;
using Windows.Foundation;

namespace RutaWave.App.PlayerPage;

/// <summary>A word that fills from the left as it is sung. Only the words of the current line have the second, bright copy.</summary>
internal sealed partial class KaraokeWord : Grid
{
    private TextBlock? _fill;
    private double _progress;

    public KaraokeWord(TimedLyrics.Word word)
    {
        Word = word;
        // The gaps between the letters are part of the word for a click.
        Background = AppResources.Get<Brush>("TransparentBrush");
        SetCurrent(false);
    }

    public TimedLyrics.Word Word { get; }

    public void SetCurrent(bool isCurrent)
    {
        Children.Clear();
        Children.Add(MakeText(isCurrent, "TextSecondaryBrush"));
        _fill = null;
        _progress = 0;
        if (isCurrent)
        {
            _fill = MakeText(isCurrent, "TextPrimaryBrush");
            // A geometry belongs to one element, and the line may be current again later.
            _fill.Clip = new RectangleGeometry();
            _fill.SizeChanged += (_, _) => ShowProgress();
            Children.Add(_fill);
            ShowProgress();
        }
    }

    public void Fill(double progress)
    {
        if (_progress != progress)
        {
            _progress = progress;
            ShowProgress();
        }
    }

    private void ShowProgress()
    {
        if (_fill is not null)
        {
            _fill.Clip.Rect = new Rect(0, 0, _fill.ActualWidth * _progress, _fill.ActualHeight);
        }
    }

    private TextBlock MakeText(bool isCurrent, string brushKey)
    {
        TextBlock text = new()
        {
            Text = Word.Text,
            Style = AppResources.Style(isCurrent ? "LyricsCurrentTextStyle" : "LyricsTextStyle"),
            Foreground = AppResources.Get<Brush>(brushKey),
            TextWrapping = TextWrapping.Wrap,
        };
        // Narrator reads the line.
        AutomationProperties.SetAccessibilityView(text, AccessibilityView.Raw);
        return text;
    }
}
