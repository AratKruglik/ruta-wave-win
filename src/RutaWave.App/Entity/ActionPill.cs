using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using RutaWave.App.Theme;
using Windows.Foundation;

namespace RutaWave.App.Entity;

/// <summary>A page action with an icon and a title, which drops the title where the row is narrow (see <see cref="ActionRow"/>).</summary>
internal sealed partial class ActionPill : Button
{
    private readonly IconAndTitle _content = new();

    public ActionPill(Action onClick)
    {
        Content = _content;
        AllowFocusOnInteraction = false;
        Click += (_, _) => onClick();
    }

    public bool ShowsTitle
    {
        set => _content.ShowsTitle = value;
    }

    public double TitledWidth => CompactWidth + AppResources.Get<double>("Space8") + _content.TitleWidth;

    public double CompactWidth => _content.IconWidth + Padding.Left + Padding.Right + BorderThickness.Left + BorderThickness.Right;

    public void Show(string title, IconElement icon, bool isProminent)
    {
        Style = AppResources.Style(isProminent ? "ProminentPillButtonStyle" : "PillButtonStyle");
        _content.Show(title, icon);
        AutomationProperties.SetName(this, title);
        ToolTipService.SetToolTip(this, title);
    }

    private sealed partial class IconAndTitle : Panel
    {
        private readonly TextBlock _title = new() { IsHitTestVisible = false };

        public bool ShowsTitle
        {
            get;
            set
            {
                if (field != value)
                {
                    field = value;
                    _title.Opacity = value ? 1 : 0;
                    InvalidateMeasure();
                }
            }
        } = true;

        public double IconWidth { get; private set; }

        /// <summary>Known while the title is hidden too, so that the row can tell when it fits again.</summary>
        public double TitleWidth { get; private set; }

        public void Show(string title, IconElement icon)
        {
            _title.Text = title;
            Children.Clear();
            Children.Add(icon);
            Children.Add(_title);
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            double height = 0;
            foreach (UIElement child in Children)
            {
                child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                height = Math.Max(height, child.DesiredSize.Height);
            }

            IconWidth = Children.Count > 0 ? Children[0].DesiredSize.Width : 0;
            TitleWidth = _title.DesiredSize.Width;
            return new Size(IconWidth + (ShowsTitle ? AppResources.Get<double>("Space8") + TitleWidth : 0), height);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            double x = 0;
            foreach (UIElement child in Children)
            {
                // A hidden title takes no room, or UI Automation would report a button wider than the one on screen.
                Size size = ShowsTitle || !ReferenceEquals(child, _title) ? child.DesiredSize : default;
                child.Arrange(new Rect(x, (finalSize.Height - size.Height) / 2, size.Width, size.Height));
                x += size.Width + AppResources.Get<double>("Space8");
            }

            return finalSize;
        }
    }
}
