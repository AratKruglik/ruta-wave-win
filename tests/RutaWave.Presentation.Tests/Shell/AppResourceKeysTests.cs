using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using RutaWave.Presentation.Components;
using Xunit;

namespace RutaWave.Presentation.Tests.Shell;

/// <summary>A key misspelt in code fails only when the view opens, on Windows; this finds it on any OS.</summary>
public sealed partial class AppResourceKeysTests
{
    private static readonly string[] ViewFolders = ["Shell", "NowPlaying", "Components", "Browse", "Search"];

    [Fact]
    public void EveryKeyReadInCodeIsInTheThemeDictionaries()
    {
        string app = AppDirectory();
        HashSet<string> defined = ThemeKeys();
        string[] read = [.. ViewFolders.SelectMany(folder => Directory.GetFiles(Path.Combine(app, folder), "*.cs"))
            .SelectMany(file => ThemeKey().Matches(File.ReadAllText(file))).Select(match => match.Value.Trim('"')).Distinct()];

        Assert.NotEmpty(read);
        Assert.DoesNotContain(read, key => !defined.Contains(key));
    }

    [Fact]
    public void EveryMenuIconIsInTheThemeDictionaries()
    {
        HashSet<string> defined = ThemeKeys();
        string[] icons = [.. Enum.GetValues<ItemAction>().Select(action => new ItemMenuEntry(action).IconKey).OfType<string>()];
        Assert.NotEmpty(icons);
        Assert.DoesNotContain(icons, key => !defined.Contains(key));
    }

    /// <summary>WinUI shrinks a radius that is too large on each axis alone, which turns a wide button into an ellipse.</summary>
    [Fact]
    public void APillIsRoundedByHalfItsHeight()
    {
        string theme = Path.Combine(AppDirectory(), "Theme");
        XNamespace ui = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        Dictionary<string, string> metrics = XDocument.Load(Path.Combine(theme, "Metrics.xaml")).Root!.Elements()
            .ToDictionary(element => element.Attribute(x + "Key")!.Value, element => element.Value);
        XElement[] pills = [.. XDocument.Load(Path.Combine(theme, "Buttons.xaml")).Descendants(ui + "Style")
            .Where(style => style.Attribute(x + "Key")?.Value.EndsWith("PillButtonStyle", StringComparison.Ordinal) == true)];

        Assert.Equal(2, pills.Length);
        foreach (XElement pill in pills)
        {
            string radius = pill.Elements(ui + "Setter").Single(setter => setter.Attribute("Property")?.Value == "CornerRadius")
                .Attribute("Value")!.Value["{StaticResource ".Length..^1];
            Assert.Equal(
                double.Parse(metrics["PillHeight"], CultureInfo.InvariantCulture) / 2,
                double.Parse(metrics[radius], CultureInfo.InvariantCulture));
        }
    }

    [GeneratedRegex("\"(?:Space|Icon|Avatar|Search|Dropdown|Entity|PagePush|TitleBar|PlayerBar|Account|Hit|Progress|Artwork|Video|Volume|Compact|Card|CornerRadius|Radius|Row|Chip|Rank|Explicit|MoodGenre|Explore|Paused|Unavailable|QuickPick|Filter|ArtistColumn|Empty|Inline|Header|Wide|Pill|Episode)\\w+\"|\"\\w+(?:Style|Brush)\"")]
    private static partial Regex ThemeKey();

    private static HashSet<string> ThemeKeys()
    {
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        return [.. Directory.GetFiles(Path.Combine(AppDirectory(), "Theme"), "*.xaml")
            .SelectMany(file => XDocument.Load(file).Descendants().Attributes(x + "Key")).Select(key => key.Value)];
    }

    private static string AppDirectory([CallerFilePath] string path = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!, "..", "..", "..", "src", "RutaWave.App"));
}
