using Microsoft.Windows.ApplicationModel.Resources;
using RutaWave.App.Localization;
using RutaWave.Presentation.Localization;
using Xunit;

namespace RutaWave.App.Tests;

public class ResourceStringsTests
{
    [Theory]
    [InlineData("uk-UA", "uk", "Вийти з RutaWave", "5 пісень")]
    [InlineData("en-US", "en", "Exit RutaWave", "5 songs")]
    [InlineData("de-DE", "en", "Exit RutaWave", "5 songs")]
    public void ReadsTheBuiltResourceIndex(string language, string resolved, string quit, string count)
    {
        ResourceManager manager = new(Path.Combine(AppContext.BaseDirectory, "RutaWave.pri"));
        ResourceContext context = manager.CreateResourceContext();
        context.QualifierValues[KnownResourceQualifierName.Language] = language;

        IStrings strings = new ResourceStrings(manager, context);

        Assert.Equal(resolved, strings.Culture.TwoLetterISOLanguageName);
        Assert.Equal(quit, strings.GetString(StringKeys.QuitRutaWave));
        Assert.Equal(count, strings.Plural(StringKeys.CountSongs, 5, 5));
        Assert.Equal("NoSuchKey", strings.GetString("NoSuchKey"));
    }
}
