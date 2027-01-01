using System.Globalization;
using RutaWave.Presentation.Localization;
using Xunit;

namespace RutaWave.Presentation.Tests.Localization;

public sealed class StringsTests
{
    // AC3.3: the second number picks the form, the arguments keep their order.
    [Theory]
    [InlineData("uk-UA", 1, 5, "Вподобано 1 з 5 пісень")]
    [InlineData("uk-UA", 5, 1, "Вподобано 5 з 1 пісні")]
    [InlineData("en-US", 1, 5, "Liked 1 of 5 songs")]
    [InlineData("en-US", 5, 1, "Liked 5 of 1 song")]
    public void TotalPicksTheFormOfTheLikedCount(string language, long liked, long total, string expected)
    {
        IStrings strings = DictionaryStrings.FromResw(language);

        Assert.Equal(expected, strings.Plural(StringKeys.LikedCountOfCountSongs, total, liked, total));
    }

    // AC3.3 for all six keys whose form depends on the second number.
    [Theory]
    [InlineData("Added the first %lld of %lld songs to the queue")]
    [InlineData("Disliked %lld of %lld songs")]
    [InlineData("Disliked %lld of %lld songs. YouTube Music is limiting requests, try again later")]
    [InlineData("Liked %lld of %lld songs")]
    [InlineData("Liked %lld of %lld songs. YouTube Music is limiting requests, try again later")]
    [InlineData("Playing the first %lld of %lld songs next")]
    public void EverySubstitutionKeyCountsByItsSecondNumber(string catalogKey)
    {
        foreach (string language in LocalizationFiles.Languages)
        {
            IStrings strings = DictionaryStrings.FromResw(language);
            string entry = LocalizationFiles.Resw(language).First(e => e.Comment == catalogKey).Name;
            string name = entry[..entry.LastIndexOf('.')];
            string form = language == "uk-UA" ? "many" : "other";

            string actual = strings.Plural(name, 5, 3, 5);

            Assert.Equal(string.Format(strings.Culture, strings.GetString($"{name}.{form}"), 3, 5), actual);
            Assert.Matches(@"3\D+5", actual);
        }
    }

    // Proposal 5 (ФВ 3): numbers are grouped by the language of the strings, not by the current culture.
    [Theory]
    [InlineData("uk-UA", "12\u00A0345 пісень")]
    [InlineData("en-US", "12,345 songs")]
    public void CountsAreGroupedByTheStringsLanguage(string language, string expected)
    {
        IStrings strings = DictionaryStrings.FromResw(language);
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");

            Assert.Equal(expected, strings.Plural(StringKeys.CountSongs, 12345, 12345));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    // Edge case: a missing resource must not crash the app.
    [Fact]
    public void MissingKeyIsReturnedAsItself()
    {
        IStrings strings = new DictionaryStrings(new CultureInfo("en-US"), new Dictionary<string, string>());

        Assert.Equal("NoSuchKey", strings.GetString("NoSuchKey"));
        Assert.Equal("NoSuchKey", strings.Format("NoSuchKey", 1));
    }
}
