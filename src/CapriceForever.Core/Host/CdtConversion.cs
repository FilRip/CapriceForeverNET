namespace CapriceForever.Core.Host;

/// <summary>What a conversion to CDT made.</summary>
public sealed record CdtConversion(byte[] File, int DataBlocks, int DirectBlocks, int Pauses);
