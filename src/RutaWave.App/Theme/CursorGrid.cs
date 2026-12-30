using Microsoft.UI.Input;
using Microsoft.UI.Xaml.Controls;

namespace RutaWave.App.Theme;

/// <summary>
/// Exposes <c>UIElement.ProtectedCursor</c> cleanly without reflection so styles and
/// interactive surfaces can set a pointing hand cursor on hover.
/// </summary>
public sealed class CursorGrid : Grid
{
    public InputCursor? Cursor
    {
        get => ProtectedCursor;
        set => ProtectedCursor = value;
    }
}
