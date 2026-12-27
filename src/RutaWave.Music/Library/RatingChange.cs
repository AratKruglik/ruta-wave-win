using RutaWave.Music.Catalog;
using RutaWave.Music.SharedKernel;

namespace RutaWave.Music.Library;

public sealed record RatingChange(VideoId VideoId, Rating? Previous, Rating Rating);
