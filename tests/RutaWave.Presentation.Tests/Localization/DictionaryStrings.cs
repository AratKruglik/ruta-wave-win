using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using RutaWave.Presentation.Localization;

namespace RutaWave.Presentation.Tests.Localization;

internal sealed class DictionaryStrings(CultureInfo culture, IReadOnlyDictionary<string, string> values) : IStrings
{
    public CultureInfo Culture { get; } = culture;

    public string GetString(string key) => values.TryGetValue(key, out string? value) ? value : key;

    public static DictionaryStrings FromResw(string language) =>
        new(new CultureInfo(language), LocalizationFiles.Resw(language).ToDictionary(e => e.Name, e => e.Value));
}

internal sealed record ReswEntry(string Name, string Value, string Comment);

internal static class LocalizationFiles
{
    public static readonly string[] Languages = ["en-US", "uk-UA"];

    public static readonly string[] Forms = ["one", "few", "many", "other"];

    public static List<ReswEntry> Resw(string language) =>
        XDocument.Load(RepoPath("src", "RutaWave.App", "Strings", language, "Resources.resw"))
            .Root!
            .Elements("data")
            .Select(d => new ReswEntry((string)d.Attribute("name")!, (string)d.Element("value")!, (string?)d.Element("comment") ?? ""))
            .ToList();

    public static JsonObject Catalog() => Json("Localizable.xcstrings")["strings"]!.AsObject();

    public static JsonNode Overrides() => Json("windows-overrides.json");

    private static JsonNode Json(string file) => JsonNode.Parse(File.ReadAllText(RepoPath("assets", "strings", file)))!;

    private static string RepoPath(params string[] parts)
    {
        DirectoryInfo? dir = new FileInfo(SourcePath()).Directory;
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "RutaWave.Neutral.slnf")))
        {
            dir = dir.Parent;
        }

        return Path.Combine([dir?.FullName ?? throw new DirectoryNotFoundException("RutaWave.Neutral.slnf not found."), .. parts]);
    }

    private static string SourcePath([CallerFilePath] string path = "") => path;
}
