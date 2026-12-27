using System.Text.Json.Serialization;
using RutaWave.Music.SharedKernel;

namespace RutaWave.Auth;

/// <summary>
/// Source-generated JSON serialization metadata for trimming-safe builds of <c>RutaWave.Auth</c>.
/// </summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(SelectedChannel))]
[JsonSerializable(typeof(List<SessionCookie>))]
[JsonSerializable(typeof(IReadOnlyList<SessionCookie>))]
internal sealed partial class AuthJsonContext : JsonSerializerContext;
