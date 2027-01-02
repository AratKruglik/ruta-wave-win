using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using RutaWave.App.Theme;
using Windows.Foundation;

namespace RutaWave.App.Components;

/// <summary>One choice of a few: segments in a line, or a combo box where the line does not fit.</summary>
internal sealed partial class SegmentedPicker : UserControl
{
    private readonly Border _line;
    private readonly StackPanel _segments = new() { Orientation = Orientation.Horizontal };
    private readonly ComboBox _box = new() { Visibility = Visibility.Collapsed };
    private readonly string _group = Guid.NewGuid().ToString();
    private readonly Action<int> _onSelect;
    private List<string> _titles = [];
    private double? _lineWidth;
    private bool _isUpdating;

    /// <param name="onSelect">Receives the index of the choice made by the user.</param>
    public SegmentedPicker(string name, Action<int> onSelect)
    {
        _onSelect = onSelect;
        IsTabStop = false;
        _line = new Border
        {
            Background = AppResources.Get<Brush>("SurfaceFillBrush"),
            CornerRadius = AppResources.Get<CornerRadius>("CornerRadiusCard"),
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = _segments,
        };
        AutomationProperties.SetName(_segments, name);
        AutomationProperties.SetName(_box, name);
        _box.SelectionChanged += (_, _) => Select(_box.SelectedIndex);
        Grid root = new() { Children = { _line, _box } };
        root.SizeChanged += (_, _) => Fit();
        Content = root;
    }

    private int Selected { get; set; } = -1;

    /// <param name="isEnabled">Tells which choices can be made; every one unless given.</param>
    public void Show(IReadOnlyList<string> titles, int selected, Func<int, bool>? isEnabled = null)
    {
        _isUpdating = true;
        if (!titles.SequenceEqual(_titles))
        {
            _titles = [.. titles];
            _segments.Children.Clear();
            _box.Items.Clear();
            for (int i = 0; i < titles.Count; i++)
            {
                int index = i;
                RadioButton segment = new()
                {
                    Content = titles[i],
                    GroupName = _group,
                    Style = AppResources.Style("SegmentStyle"),
                    // Space after a click still pauses the song.
                    AllowFocusOnInteraction = false,
                };
                segment.Checked += (_, _) => Select(index);
                _segments.Children.Add(segment);
                _box.Items.Add(new ComboBoxItem { Content = titles[i] });
            }

            _lineWidth = null;
            Fit();
        }

        Selected = selected;
        for (int i = 0; i < _segments.Children.Count; i++)
        {
            RadioButton segment = (RadioButton)_segments.Children[i];
            segment.IsChecked = i == selected;
            segment.IsEnabled = ((ComboBoxItem)_box.Items[i]).IsEnabled = isEnabled?.Invoke(i) ?? true;
        }

        _box.SelectedIndex = selected;
        _isUpdating = false;
    }

    private void Select(int index)
    {
        if (!_isUpdating && index >= 0 && index != Selected)
        {
            Selected = index;
            _onSelect(index);
        }
    }

    private void Fit()
    {
        double available = ((FrameworkElement)Content).ActualWidth;
        if (available <= 0 || _titles.Count == 0)
        {
            return;
        }

        if (_lineWidth is null)
        {
            _line.Visibility = Visibility.Visible;
            _line.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            _lineWidth = _line.DesiredSize.Width;
        }

        bool fits = _lineWidth <= available;
        _line.Visibility = fits ? Visibility.Visible : Visibility.Collapsed;
        _box.Visibility = fits ? Visibility.Collapsed : Visibility.Visible;
    }
}
