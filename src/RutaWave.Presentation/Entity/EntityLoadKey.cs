namespace RutaWave.Presentation.Entity;

public sealed record EntityLoadKey(EntityKind Kind, int Attempt, bool IsReady);
