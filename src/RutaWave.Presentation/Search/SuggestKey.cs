namespace RutaWave.Presentation.Search;

/// <summary>The suggestions are asked for again when this changes.</summary>
public readonly record struct SuggestKey(string Text, bool IsOpen);
