using System.Globalization;

namespace RutaWave.Presentation.Localization;

/// <summary>CLDR plural forms of whole numbers: Ukrainian, and the English rule for every other language.</summary>
public static class PluralRules
{
    public static string Form(CultureInfo culture, long count)
    {
        ArgumentNullException.ThrowIfNull(culture);

        if (culture.TwoLetterISOLanguageName != "uk")
        {
            return count == 1 ? "one" : "other";
        }

        return (count % 10, count % 100) switch
        {
            (1, not 11) => "one",
            ( >= 2 and <= 4, < 12 or > 14) => "few",
            _ => "many",
        };
    }
}
