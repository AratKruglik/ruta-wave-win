using System.Globalization;
using RutaWave.Presentation.Localization;
using Xunit;

namespace RutaWave.Presentation.Tests.Localization;

public sealed class PluralRulesTests
{
    // AC3.1
    [Theory]
    [InlineData(0, "many")]
    [InlineData(1, "one")]
    [InlineData(2, "few")]
    [InlineData(5, "many")]
    [InlineData(11, "many")]
    [InlineData(21, "one")]
    [InlineData(22, "few")]
    [InlineData(25, "many")]
    [InlineData(101, "one")]
    [InlineData(111, "many")]
    public void UkrainianFormFollowsTheLastDigits(long count, string form) =>
        Assert.Equal(form, PluralRules.Form(new CultureInfo("uk-UA"), count));

    // AC3.2; German falls back to the English text, so it takes the English rule too.
    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    public void EnglishRuleIsOneForOneAndOtherForTheRest(string culture)
    {
        long[] counts = [0, 1, 2, 5, 11, 21, 22, 25, 101, 111];

        Assert.All(counts, count => Assert.Equal(count == 1 ? "one" : "other", PluralRules.Form(new CultureInfo(culture), count)));
    }
}
