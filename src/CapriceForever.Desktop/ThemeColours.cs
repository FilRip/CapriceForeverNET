namespace CapriceForever.Desktop;

/// <summary>The colours of the theme of the user, in the settings (#RRGGBB; null: the accent colour of the user).</summary>
public sealed class ThemeColours
{
    public string Background { get; set; }
    public string Controls { get; set; }
    public string Text { get; set; }
    public string Accent { get; set; }
}
