using System.Reflection;

namespace RutaWave.Auth;

internal static class GoogleSupportedDomains
{
    private const string ResourceName = "RutaWave.Auth.Data.google-supported-domains.txt";

    // Snapshot of https://www.google.com/supported_domains taken 2026-11-18; refresh manually when Google adds a ccTLD.
    internal static IReadOnlySet<string> All { get; } = Load();

    private static HashSet<string> Load()
    {
        Assembly assembly = typeof(GoogleSupportedDomains).Assembly;
        using Stream stream = assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Missing embedded resource '{ResourceName}'.");
        using StreamReader reader = new(stream);

        HashSet<string> domains = new(StringComparer.OrdinalIgnoreCase);
        while (reader.ReadLine() is { } line)
        {
            string trimmed = line.Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith('#'))
            {
                continue;
            }

            domains.Add(trimmed);
        }

        return domains;
    }
}
