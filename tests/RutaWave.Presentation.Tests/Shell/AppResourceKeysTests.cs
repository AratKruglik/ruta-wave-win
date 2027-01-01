using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace RutaWave.Presentation.Tests.Shell;

/// <summary>A key misspelt in code fails only when the view opens, on Windows; this finds it on any OS.</summary>
public sealed partial class AppResourceKeysTests
{
    [Fact]
    public void EveryKeyReadInCodeIsInTheThemeDictionaries()
    {
        string app = AppDirectory();
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        HashSet<string> defined = [.. Directory.GetFiles(Path.Combine(app, "Theme"), "*.xaml")
            .SelectMany(file => XDocument.Load(file).Descendants().Attributes(x + "Key")).Select(key => key.Value)];
        string[] read = [.. Directory.GetFiles(Path.Combine(app, "Shell"), "*.cs")
            .SelectMany(file => ThemeKey().Matches(File.ReadAllText(file))).Select(match => match.Value.Trim('"')).Distinct()];

        Assert.NotEmpty(read);
        Assert.DoesNotContain(read, key => !defined.Contains(key));
    }

    [GeneratedRegex("\"(?:Space|Icon|Avatar|SearchField|PagePush|TitleBar|PlayerBar|Account|Hit)\\w+\"|\"\\w+(?:Style|Brush)\"")]
    private static partial Regex ThemeKey();

    private static string AppDirectory([CallerFilePath] string path = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!, "..", "..", "..", "src", "RutaWave.App"));
}
