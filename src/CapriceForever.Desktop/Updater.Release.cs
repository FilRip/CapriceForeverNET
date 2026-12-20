#if !MOBILE
using System;

namespace CapriceForever.Desktop;

public static partial class Updater
{
    /// <summary>The last release: its version, the address of its page and the package of this system (null: none).</summary>
    public sealed record Release(Version Version, string Tag, string PageUrl, string AssetName, string AssetUrl);
}
#endif
