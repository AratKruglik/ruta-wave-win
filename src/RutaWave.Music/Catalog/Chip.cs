namespace RutaWave.Music.Catalog;

/// <summary>
/// A Home chip uses <paramref name="Target"/>; a search filter chip uses <paramref name="SearchParams"/>.
/// </summary>
public sealed record Chip(
    string Title,
    BrowseTarget? Target = null,
    string? SearchParams = null,
    bool IsSelected = false,
    WatchTarget? WatchTarget = null);
