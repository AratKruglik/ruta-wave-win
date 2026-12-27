using System.Text.RegularExpressions;
using Xunit;

namespace RutaWave.PlayerEngine.Tests;

public class FixturePrivacyTests
{
    private static readonly (string Name, string Pattern)[] Forbidden =
    [
        ("cookie assignment", @"\b(SAPISID|__Secure-[0-9A-Za-z-]+|SID|HSID|SSID|APISID|LOGIN_INFO)="),
        ("cookie or auth key", @"""(SAPISID|Authorization|Cookie)"""),
        ("email address", @"[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}"),
        ("visitor or account key", @"""(visitorData|VISITOR_DATA|responseContext|activeAccountHeaderRenderer|accountName)"""),
        ("unscrubbed token", @"""(continuation|token|feedbackToken|videoPlaybackPositionFeedbackToken)""\s*:\s*""(?!PLACEHOLDER_)"),
        ("masked name with a live channel link", @"""browseId"":\s*""(?!UCplaceholder)[^""]*""\s*\}\s*\},\s*""text"":\s*""Placeholder Name"""),
        ("player payload key or cpn", @"""(responseContext|streamingData|playbackTracking|attestation)""|[?&]cpn="),
    ];

    private static string FixturesDirectory => Path.Combine(AppContext.BaseDirectory, "Fixtures");

    public static TheoryData<string> FixtureFiles()
    {
        TheoryData<string> data = new();
        if (Directory.Exists(FixturesDirectory))
        {
            foreach (string file in Directory.GetFiles(FixturesDirectory, "*.json").OrderBy(Path.GetFileName, StringComparer.Ordinal))
            {
                data.Add(file);
            }
        }

        return data;
    }

    [Fact]
    public void FixtureDirectoryIsNotEmpty()
    {
        Assert.NotEmpty(Directory.GetFiles(FixturesDirectory, "*.json"));
    }

    [Theory]
    [MemberData(nameof(FixtureFiles))]
    public void FixtureHoldsNoPersonalData(string file)
    {
        string text = File.ReadAllText(file);
        List<string> found = Violations(text);
        Assert.True(found.Count == 0, $"{Path.GetFileName(file)} contains {string.Join(", ", found)}");
    }

    [Fact]
    public void GuardRejectsLeakedValuesAndAcceptsPlaceholders()
    {
        string leaked = """{"visitorData":"abc","continuation":"RealToken","mail":"a@b.com","c":"SAPISID=x","Cookie":"y","playbackTracking":{},"u":"https://x/?cpn=abc","r":{"navigationEndpoint":{"browseEndpoint":{"browseId":"UCreal"}},"text":"Placeholder Name"}}""";
        Assert.Equal(Forbidden.Length, Violations(leaked).Count);
        Assert.Empty(Violations("""{"continuation":"PLACEHOLDER_CONTINUATION_1","videoDetails":{}}"""));
    }

    private static List<string> Violations(string text) =>
        Forbidden.Where(entry => Regex.IsMatch(text, entry.Pattern)).Select(entry => entry.Name).ToList();
}
