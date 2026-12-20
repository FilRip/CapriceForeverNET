using System.Collections.Generic;

namespace CapriceForever.Core.Host;

/// <summary>Detail of a block: its fields, its data (null: none), the AMSDOS header (null: none), its timings.</summary>
public sealed record CdtBlockDetail(int Index, int Id, string FullLabel, List<string> Info, byte[] Data, List<string> Header,
    (string Label, int Value)[] Params);
