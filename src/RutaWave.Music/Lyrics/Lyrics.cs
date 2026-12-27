namespace RutaWave.Music.Lyrics;

/// <summary><see cref="Text"/> uses <c>\n</c> line breaks and keeps blank lines.</summary>
public sealed record Lyrics(string Text, string? Source);
