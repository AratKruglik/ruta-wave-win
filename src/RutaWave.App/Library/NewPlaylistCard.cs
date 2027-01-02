using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using RutaWave.App.Entity;
using RutaWave.App.Theme;

namespace RutaWave.App.Library;

/// <summary>The first card of the Playlists section: a plus where the others have a cover.</summary>
internal sealed partial class NewPlaylistCard : UserControl
{
    private readonly Border _tile;
    private bool _isHovering;
    private bool _isFocused;

    public NewPlaylistCard(string title, Action onClick)
    {
        IsTabStop = false;
        VerticalAlignment = VerticalAlignment.Top;
        FontIcon plus = PageActions.Glyph("IconAddGlyph");
        plus.FontSize = AppResources.Get<double>("IconPlaySize");
        _tile = new Border { Child = plus, CornerRadius = AppResources.Get<CornerRadius>("CornerRadiusCard") };
        StackPanel content = new() { Spacing = AppResources.Get<double>("Space8") };
        content.Children.Add(_tile);
        content.Children.Add(new TextBlock
        {
            Text = title,
            Style = AppResources.Style("TitleTextStyle"),
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        Button button = new()
        {
            Content = content,
            Style = AppResources.Style("IconButtonNoneStyle"),
            CornerRadius = AppResources.Get<CornerRadius>("CornerRadiusCard"),
            AllowFocusOnInteraction = false,
        };
        ThemeBehavior.SetUseHandCursor(button, true);
        AutomationProperties.SetName(button, title);
        button.Click += (_, _) => onClick();
        PointerEntered += (_, _) => Update(true, _isFocused);
        PointerExited += (_, _) => Update(false, _isFocused);
        PointerCanceled += (_, _) => Update(false, _isFocused);
        button.GotFocus += (_, _) => Update(_isHovering, true);
        button.LostFocus += (_, _) => Update(_isHovering, false);
        Content = button;
        Resize(AppResources.Get<double>("CardSize"));
        Update(false, false);
    }

    public void Resize(double width) => Width = _tile.Width = _tile.Height = width;

    private void Update(bool isHovering, bool isFocused)
    {
        _isHovering = isHovering;
        _isFocused = isFocused;
        _tile.Background = AppResources.Get<Brush>(isHovering || isFocused ? "SurfaceRaisedBrush" : "SurfaceFillBrush");
    }
}
