using System.Globalization;

namespace RutaWave.InnerTube;

/// <summary>
/// Reads <c>hl</c> and <c>gl</c> from <see cref="CultureInfo.CurrentUICulture"/>, falling back to <c>en</c>/<c>US</c>.
/// </summary>
public sealed class SystemInnerTubeLocaleProvider : IInnerTubeLocaleProvider
{
    public static SystemInnerTubeLocaleProvider Shared { get; } = new();

    public InnerTubeLocale GetCurrent()
    {
        CultureInfo culture = CultureInfo.CurrentUICulture;
        string language = string.IsNullOrWhiteSpace(culture.TwoLetterISOLanguageName)
            || culture.TwoLetterISOLanguageName == "iv"
            ? "en"
            : culture.TwoLetterISOLanguageName;

        string region = "US";
        try
        {
            if (!culture.IsNeutralCulture && culture.Name.Length > 0)
            {
                RegionInfo regionInfo = new(culture.Name);
                if (!string.IsNullOrWhiteSpace(regionInfo.TwoLetterISORegionName))
                {
                    region = regionInfo.TwoLetterISORegionName;
                }
            }
        }
        catch (ArgumentException)
        {
            region = "US";
        }

        return new InnerTubeLocale(language, region);
    }
}
