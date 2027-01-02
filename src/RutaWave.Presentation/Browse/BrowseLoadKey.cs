namespace RutaWave.Presentation.Browse;

/// <summary>A page loads again when this changes.</summary>
public readonly record struct BrowseLoadKey(BrowseSource Source, int Attempt, bool IsReady);
