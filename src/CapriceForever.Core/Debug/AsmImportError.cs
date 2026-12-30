// CapriceForever.Core - An error of a source imported (AsmImport): its line (from 1), its text, the message.
namespace CapriceForever.Core.Debug;

public sealed record AsmImportError(int Line, string Text, string Message);
