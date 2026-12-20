using System.Collections.Generic;

namespace CapriceForever.Desktop.Input;

public static partial class KeyboardMapper
{
    internal sealed class FileData
    {
        public int? Layout { get; set; }
        public Dictionary<string, string> Keys { get; set; } = [];
        public Dictionary<string, string> Symbols { get; set; } = [];
    }
}
