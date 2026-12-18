// The JSON files of the application (settings.json, keyboard.json, the documents of the phones), written by code
// generated at compile time and not by reflection: the same files, but also with the iOS version, compiled to
// native code (NativeAOT), where System.Text.Json can not discover the types at run time.
// (Metadata mode: the "fast path" mode of .NET 8 writes an empty array ("") for a null byte[].)
using System.Collections.Generic;
using System.Text.Json.Serialization;
using CapriceForever.Desktop.Input;

namespace CapriceForever.Desktop;

[JsonSourceGenerationOptions(WriteIndented = true, GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(AppSettings))]
[JsonSerializable(typeof(KeyboardMapper.FileData))]
[JsonSerializable(typeof(Dictionary<string, string>))]
internal partial class AppJson : JsonSerializerContext
{
}
