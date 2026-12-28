using System.Text.Json.Serialization;

namespace RutaWave.AppSettings;

[JsonSerializable(typeof(bool))]
[JsonSerializable(typeof(double))]
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(List<string>))]
[JsonSerializable(typeof(Dictionary<string, string>))]
internal sealed partial class AppSettingsJsonContext : JsonSerializerContext;
