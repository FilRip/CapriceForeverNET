// The JSON of the engine (machine settings in the .snr files), written by code generated at compile time and not
// by reflection: the same files, but also with the iOS version, compiled to native code (NativeAOT), where
// System.Text.Json can not discover the types at run time.
// (Metadata mode: the "fast path" mode of .NET 8 writes an empty array ("") for a null byte[].)
using System.Text.Json.Serialization;
using CapriceForever.Core.Host;

namespace CapriceForever.Core;

[JsonSourceGenerationOptions(IncludeFields = true, GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(CpcSettings))]
internal partial class CoreJsonContext : JsonSerializerContext
{
}
