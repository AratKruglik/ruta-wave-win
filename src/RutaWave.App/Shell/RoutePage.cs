using Microsoft.UI.Xaml.Controls;

namespace RutaWave.App.Shell;

/// <summary>A section root or a pushed page inside a section's frame.</summary>
internal abstract partial class RoutePage : Page
{
    public abstract void ApplyLayout(PageLayout layout);

    /// <summary>The active section was selected again.</summary>
    public abstract void ScrollToTop();
}
