namespace CapriceForever.Desktop;

/// <summary>The colours of the theme of the user, in the settings (#RRGGBB; null: the accent colour of the user).</summary>
public sealed class ThemeColours
{
    public string Background { get; set; }
    public string Controls { get; set; }
    public string Text { get; set; }
    public string Accent { get; set; }

    // the disassembly of the Z80 debugger (null: those of the theme)
    public string DasmLabel { get; set; }
    public string DasmComment { get; set; }
    public string DasmAuto { get; set; }
    public string DasmAddress { get; set; }
    public string DasmBytes { get; set; }
    public string DasmInstruction { get; set; }

    /// <summary>The bytes modified (null: that of the theme).</summary>
    public string Modified { get; set; }
}
