namespace RutaWave.Presentation.Search;

/// <summary>A results page loads again when this changes.</summary>
public readonly record struct SearchLoadKey(string Query, string? Filter, int Attempt, bool IsReady);
