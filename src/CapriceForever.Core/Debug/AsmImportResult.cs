// CapriceForever.Core - A source imported (AsmImport): the bytes assembled (their address, in the order of the
// source), the labels and the comments to put in the debugger, the entry point (run), the errors (nothing to write
// when there is one).
using System.Collections.Generic;

namespace CapriceForever.Core.Debug;

public sealed class AsmImportResult
{
    /// <summary>The bytes assembled, by blocks of consecutive addresses (org, ds...).</summary>
    public List<(ushort Address, byte[] Bytes)> Chunks { get; } = [];

    /// <summary>The labels of the source at their address (those the debugger accepts as names).</summary>
    public Dictionary<ushort, string> Labels { get; } = [];

    /// <summary>The comments of the source (the lines "; ..." above an instruction) at its address.</summary>
    public Dictionary<ushort, string> Comments { get; } = [];

    /// <summary>The address of "run" (null: none).</summary>
    public ushort? Entry { get; set; }

    public List<AsmImportError> Errors { get; } = [];

    /// <summary>The number of bytes assembled.</summary>
    public int ByteCount
    {
        get
        {
            int n = 0;
            foreach ((ushort _, byte[] b) in Chunks)
                n += b.Length;
            return n;
        }
    }
}
