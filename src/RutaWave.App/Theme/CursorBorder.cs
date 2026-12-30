using Microsoft.UI.Input;
using Microsoft.UI.Xaml.Controls;

namespace RutaWave.App.Theme;

/// <summary>
/// Exposes <see cref="UIElement.ProtectedCursor"/> cleanly without reflection so styles and
/// interactive surfaces can set a pointing hand cursor on hover.
/// </summary>
public sealed class CursorBorder : Border
{
    public InputCursor? Cursor
    {
        get => ProtectedCursor;
        set => ProtectedCursor = value;
    }
}
