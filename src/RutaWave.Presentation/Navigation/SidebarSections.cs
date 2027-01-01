using RutaWave.Presentation.Localization;

namespace RutaWave.Presentation.Navigation;

public static class SidebarSections
{
    /// <summary>Every section, in sidebar order.</summary>
    public static IReadOnlyList<SidebarSection> All { get; } = Enum.GetValues<SidebarSection>();

    /// <summary>The section stored as the <c>startingPage</c> preference; <see langword="null"/> for anything else.</summary>
    public static SidebarSection? FromPreference(string? preference)
    {
        foreach (SidebarSection section in All)
        {
            if (section.Preference() == preference)
            {
                return section;
            }
        }

        return null;
    }

    /// <summary>The value stored as the <c>startingPage</c> preference.</summary>
    public static string Preference(this SidebarSection section) => section switch
    {
        SidebarSection.Home => "home",
        SidebarSection.Explore => "explore",
        SidebarSection.Library => "library",
        SidebarSection.Podcasts => "podcasts",
        _ => throw new ArgumentOutOfRangeException(nameof(section)),
    };

    /// <summary>A <see cref="StringKeys"/> key.</summary>
    public static string TitleKey(this SidebarSection section) => section switch
    {
        SidebarSection.Home => StringKeys.Home,
        SidebarSection.Explore => StringKeys.Explore,
        SidebarSection.Library => StringKeys.Library,
        SidebarSection.Podcasts => StringKeys.Podcasts,
        _ => throw new ArgumentOutOfRangeException(nameof(section)),
    };

    public static char ShortcutDigit(this SidebarSection section) => section switch
    {
        SidebarSection.Home => '1',
        SidebarSection.Explore => '2',
        SidebarSection.Library => '3',
        SidebarSection.Podcasts => '4',
        _ => throw new ArgumentOutOfRangeException(nameof(section)),
    };

    public static bool RequiresAccount(this SidebarSection section) =>
        section is SidebarSection.Library or SidebarSection.Podcasts;
}
