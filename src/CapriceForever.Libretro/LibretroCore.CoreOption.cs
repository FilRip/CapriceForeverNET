namespace CapriceForever.Libretro;

public static partial class LibretroCore
{
    /// <summary>An option of the core, in English and in French (a null French text: the English one).</summary>
    sealed class CoreOption(string key, string category, string desc, string descFr, string info, string infoFr,
        string defaultValue, (string Value, string Label, string LabelFr)[] values)
    {
        public readonly string Key = key;
        public readonly string Category = category;
        public readonly string Desc = desc;
        public readonly string DescFr = descFr;
        public readonly string Info = info;
        public readonly string InfoFr = infoFr;
        public readonly string Default = defaultValue;
        public readonly (string Value, string Label, string LabelFr)[] Values = values;
    }
}
