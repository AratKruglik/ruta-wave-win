namespace RutaWave.AppSettings;

/// <summary>Where the main window was.</summary>
/// <param name="X">Left edge in physical screen pixels, which also names the monitor.</param>
/// <param name="Y">Top edge in physical screen pixels.</param>
/// <param name="Width">In effective pixels, so the window keeps its apparent size when the scale changes.</param>
/// <param name="Height">In effective pixels.</param>
/// <param name="IsMaximized">The other values then describe the window it restores to.</param>
public sealed record WindowPlacement(int X, int Y, double Width, double Height, bool IsMaximized);
