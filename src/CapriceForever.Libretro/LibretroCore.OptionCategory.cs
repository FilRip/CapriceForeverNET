namespace CapriceForever.Libretro;

public static partial class LibretroCore
{
    /// <summary>A group of options in the menu of RetroArch, in English and in French.</summary>
    sealed class OptionCategory(string key, string desc, string descFr, string info, string infoFr)
    {
        public readonly string Key = key;
        public readonly string Desc = desc;
        public readonly string DescFr = descFr;
        public readonly string Info = info;
        public readonly string InfoFr = infoFr;
    }
}
