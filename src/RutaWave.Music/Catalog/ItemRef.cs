namespace RutaWave.Music.Catalog;

/// <summary>
/// An artist (<c>UC…</c>) or album (<c>MPREb…</c>) link inside a subtitle.
/// </summary>
public sealed record ItemRef(string Name, string? BrowseId);
