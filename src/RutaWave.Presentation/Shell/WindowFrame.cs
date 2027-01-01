namespace RutaWave.Presentation.Shell;

/// <summary>A window or work-area rectangle; <see cref="Y"/> is the top edge and grows down.</summary>
public readonly record struct WindowFrame(double X, double Y, double Width, double Height);
