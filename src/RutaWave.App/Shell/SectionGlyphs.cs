using RutaWave.App.Theme;
using RutaWave.Presentation.Navigation;

namespace RutaWave.App.Shell;

internal static class SectionGlyphs
{
    public static string Glyph(this SidebarSection section) => AppResources.Get<string>(section switch
    {
        SidebarSection.Home => "IconHomeGlyph",
        SidebarSection.Explore => "IconGlobeGlyph",
        SidebarSection.Library => "IconLibraryGlyph",
        SidebarSection.Podcasts => "IconMicrophoneGlyph",
        _ => throw new ArgumentOutOfRangeException(nameof(section)),
    });
}
