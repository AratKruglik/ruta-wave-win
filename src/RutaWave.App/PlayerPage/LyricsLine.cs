using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using RutaWave.App.Theme;
using RutaWave.Music.Lyrics;
using RutaWave.Presentation.NowPlaying;

namespace RutaWave.App.PlayerPage;

/// <summary>A timed line. A click goes to its start, or to the start of the word under the pointer.</summary>
internal sealed partial class LyricsLine : Button
{
    private readonly TextBlock? _text;
    private readonly List<KaraokeWord> _words = [];
    private KaraokeWord? _pressed;

    public LyricsLine(TimedLyrics.Line line, bool isKaraoke, Action<double> seek)
    {
        Style = AppResources.Style("RowButtonStyle");
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        // Space after a click still pauses the song.
        AllowFocusOnInteraction = false;
        ThemeBehavior.SetUseHandCursor(this, true);
        AutomationProperties.SetName(this, line.Text);
        if (isKaraoke && line.Words.Count > 0)
        {
            WordFlow flow = new();
            foreach (TimedLyrics.Word word in line.Words)
            {
                KaraokeWord view = new(word);
                view.PointerPressed += (_, _) => _pressed = view;
                _words.Add(view);
                flow.Children.Add(view);
            }

            Content = flow;
        }
        else
        {
            Content = _text = new TextBlock { Text = line.Text, TextWrapping = TextWrapping.Wrap };
            AutomationProperties.SetAccessibilityView(_text, AccessibilityView.Raw);
        }

        PointerExited += (_, _) => _pressed = null;
        Click += (_, _) =>
        {
            double start = _pressed?.Word.Start ?? line.Start;
            _pressed = null;
            seek(start);
        };
        ShowCurrent();
    }

    /// <summary>The line is being sung.</summary>
    public bool IsCurrent
    {
        get;
        set
        {
            if (field != value)
            {
                field = value;
                ShowCurrent();
            }
        }
    }

    public void Fill(LyricsViewModel model)
    {
        foreach (KaraokeWord word in _words)
        {
            word.Fill(model.ProgressOf(word.Word, isStepped: !MotionHelper.AreAnimationsEnabled));
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new LyricsLinePeer(this);

    private void ShowCurrent()
    {
        _text?.Style = AppResources.Style(IsCurrent ? "LyricsCurrentTextStyle" : "LyricsTextStyle");
        foreach (KaraokeWord word in _words)
        {
            word.SetCurrent(IsCurrent);
        }
    }

    /// <summary>A button that also tells whether its line is the current one.</summary>
    private sealed partial class LyricsLinePeer(LyricsLine owner) : ButtonAutomationPeer(owner), ISelectionItemProvider
    {
        public bool IsSelected => owner.IsCurrent;

        public IRawElementProviderSimple? SelectionContainer => null;

        public void Select() => Invoke();

        public void AddToSelection() => Invoke();

        // The song decides which line is the current one.
        public void RemoveFromSelection()
        {
        }

        protected override object? GetPatternCore(PatternInterface patternInterface) =>
            patternInterface == PatternInterface.SelectionItem ? this : base.GetPatternCore(patternInterface);
    }
}
