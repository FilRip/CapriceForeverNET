namespace CapriceForever.Core.Host;

public sealed partial class M4SdCard
{
    /// <summary>
    /// Where a file is: in the ZIP archive entered (<paramref name="Zip"/>) or on the card; its folder, the name asked,
    /// and its real name (null when it does not exist).
    /// </summary>
    readonly record struct Located(bool Archive, string Dir, string Name, string Real);
}
