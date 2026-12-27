using System.Text.RegularExpressions;
using RutaWave.InnerTube.Tests.Support;
using Xunit;

namespace RutaWave.InnerTube.Tests;

public sealed class FixturePrivacyTests
{
    private static readonly (string Name, Regex Pattern)[] Forbidden =
    [
        ("cookie assignment", new Regex(@"\b(SAPISID|__Secure-[0-9A-Za-z-]+|SID|HSID|SSID|APISID|LOGIN_INFO)=", RegexOptions.Compiled)),
        ("cookie or auth key", new Regex(@"""(SAPISID|Authorization|Cookie)""", RegexOptions.Compiled)),
        ("email address", new Regex(@"[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}", RegexOptions.Compiled)),
        ("visitor or account key", new Regex(@"""(visitorData|VISITOR_DATA|responseContext|activeAccountHeaderRenderer|accountName)""", RegexOptions.Compiled)),
        ("unscrubbed token", new Regex(@"""(continuation|token|feedbackToken|videoPlaybackPositionFeedbackToken)""\s*:\s*""(?!PLACEHOLDER_)", RegexOptions.Compiled)),
        ("masked name with a live channel link", new Regex(@"""browseId"":\s*""(?!UCplaceholder)[^""]*""\s*\}\s*\},\s*""text"":\s*""Placeholder Name""", RegexOptions.Compiled)),
        ("tracking key", new Regex(@"""(trackingParams|clickTrackingParams|serviceTrackingParams|loggingContext)""", RegexOptions.Compiled)),
        ("facepile link", new Regex(@"""commandContext""[\s\S]{0,400}?""browseId"":\s*""(?!UCplaceholder)", RegexOptions.Compiled)),
        ("facepile avatar", new Regex(@"""avatarViewModel""[\s\S]{0,300}?""url"":\s*""(?!https://yt3\.googleusercontent\.com/placeholder)", RegexOptions.Compiled)),
        ("facepile owner", new Regex(@"""text"":\s*\{\s*""content"":\s*""(?!Placeholder Owner""|YouTube Music"")", RegexOptions.Compiled)),
    ];

    public static TheoryData<string> AllFixtureFiles()
    {
        TheoryData<string> data = [];
        foreach (string path in Fixture.All)
        {
            data.Add(Path.GetFileName(path));
        }

        return data;
    }

    [Fact]
    public void FixtureDirectoryIsNotEmpty()
    {
        Assert.NotEmpty(Fixture.All);
    }

    [Theory]
    [MemberData(nameof(AllFixtureFiles))]
    public void FixtureHoldsNoPersonalData(string fileName)
    {
        string text = File.ReadAllText(Path.Combine(Fixture.DirectoryPath, fileName));
        List<string> found = Violations(text);
        Assert.True(found.Count == 0, $"{fileName} contains {string.Join(", ", found)}");
    }

    private static List<string> Violations(string text) =>
        Forbidden.Where(entry => entry.Pattern.IsMatch(text)).Select(entry => entry.Name).ToList();

    [Fact]
    public void GuardRejectsLeakedValuesAndAcceptsPlaceholders()
    {
        const string leaked = """{"visitorData":"abc","continuation":"RealToken","videoPlaybackPositionFeedbackToken":"RealPosition","mail":"a@b.com","c":"SAPISID=x","Cookie":"y","r":{"navigationEndpoint":{"browseEndpoint":{"browseId":"UCreal"}},"text":"Placeholder Name"},"text":{"content":"Real Person"},"trackingParams":"x","e":{"commandContext":{"browseId":"UCreal"}},"v":{"avatarViewModel":{"url":"https://yt3.ggpht.com/real"}}}""";
        List<string> found = Violations(leaked);
        Assert.Equal(Forbidden.Length, found.Count);
        Assert.Empty(Violations("""{"continuation":"PLACEHOLDER_CONTINUATION_1"}"""));
        Assert.Empty(Violations("""{"text":{"content":"Placeholder Owner"}}"""));
        Assert.Equal(["unscrubbed token"], Violations("""{"videoPlaybackPositionFeedbackToken":"Real"}"""));
        Assert.Empty(Violations("""{"videoPlaybackPositionFeedbackToken":"PLACEHOLDER_FEEDBACK_1"}"""));
    }

    [Theory]
    [MemberData(nameof(AllFixtureFiles))]
    public void FixtureIsDocumented(string fileName)
    {
        string readme = File.ReadAllText(Path.Combine(Fixture.DirectoryPath, "README.md"));
        Assert.True(readme.Contains($"`{fileName}`", StringComparison.Ordinal), $"{fileName} has no README row");
    }
}
