namespace CapriceForever.Core.Host;

public unsafe partial class CpcMachine
{
    public readonly record struct DasmLine(ushort Address, int Length, string Bytes, string Text);
}
