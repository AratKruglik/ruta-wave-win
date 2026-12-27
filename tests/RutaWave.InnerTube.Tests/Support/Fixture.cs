using System.Text.Json.Nodes;

namespace RutaWave.InnerTube.Tests.Support;

internal static class Fixture
{
    public static string DirectoryPath { get; } = Path.Combine(AppContext.BaseDirectory, "Fixtures");

    public static byte[] Data(string name) =>
        File.ReadAllBytes(Path.Combine(DirectoryPath, $"{name}.json"));

    public static JsonNode Json(string name) =>
        InnerTubeJson.ParseResponse(Data(name));

    public static IReadOnlyList<string> All =>
        Directory.Exists(DirectoryPath)
            ? Directory.EnumerateFiles(DirectoryPath, "*.json")
                .OrderBy(static path => Path.GetFileName(path), StringComparer.Ordinal)
                .ToArray()
            : [];
}
