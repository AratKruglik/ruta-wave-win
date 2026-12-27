namespace RutaWave.InnerTube;

/// <summary>
/// Language (<c>hl</c>) and region (<c>gl</c>) sent in InnerTube request contexts.
/// </summary>
public readonly record struct InnerTubeLocale(string Language, string Region)
{
    public static InnerTubeLocale Default { get; } = new("en", "US");

    public string NormalizedLanguage => string.IsNullOrWhiteSpace(Language) ? "en" : Language;

    public string NormalizedRegion => string.IsNullOrWhiteSpace(Region) ? "US" : Region;
}
