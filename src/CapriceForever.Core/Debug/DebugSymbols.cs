// CapriceForever.Core - The names and the meaning of the addresses for the debugger: the labels of the user, the
// entries of the firmware (when it is in the RAM), the variables of the system, the screen (its first byte is the
// label SCREEN, the other bytes are told by their row and column). Made on the emulation thread for a refresh, then
// read only.
using System.Collections.Generic;
using CapriceForever.Core.Host;

namespace CapriceForever.Core.Debug;

public sealed class DebugSymbols
{
    readonly IReadOnlyDictionary<ushort, string> _labels;
    readonly IReadOnlyDictionary<ushort, string> _comments;

    /// <param name="labels">The labels of the user (address, name).</param>
    /// <param name="comments">The first line of the comment of the user at an address (the subject of a CALL).</param>
    /// <param name="is464">The firmware of the 464 (BASIC 1.0): other addresses for its variables.</param>
    /// <param name="firmware">The firmware is in the RAM (its jumpblocks and its variables are those of the system).</param>
    /// <param name="crtc">The 16 registers of the CRTC (the screen: its page, offset, width and height).</param>
    public DebugSymbols(IReadOnlyDictionary<ushort, string> labels, IReadOnlyDictionary<ushort, string> comments,
        bool is464, bool firmware, IReadOnlyList<int> crtc, bool french)
    {
        _labels = labels ?? new Dictionary<ushort, string>();
        _comments = comments ?? new Dictionary<ushort, string>();
        Is464 = is464;
        Firmware = firmware;
        French = french;
        int r12 = crtc != null && crtc.Count > 13 ? crtc[12] : 0x30;
        int r13 = crtc != null && crtc.Count > 13 ? crtc[13] : 0;
        ScreenPage = (ushort)((r12 & 0x30) << 10);
        ScreenOffset = (((r12 & 3) << 8) | r13) * 2 & 0x7FF;
        ScreenStart = (ushort)(ScreenPage | ScreenOffset);
        ScreenWidth = crtc != null && crtc.Count > 13 ? crtc[1] * 2 : 80;
        ScreenRows = crtc != null && crtc.Count > 13 ? crtc[6] : 25;
        ScreenRasters = crtc != null && crtc.Count > 13 ? crtc[9] + 1 : 8;
    }

    /// <summary>The symbols of a machine (emulation thread): its firmware, its CRTC, with the labels of the user.</summary>
    public static DebugSymbols Of(CpcMachine m, IReadOnlyDictionary<ushort, string> labels, IReadOnlyDictionary<ushort, string> comments, bool french,
        AssistantOptions assistant = null)
    {
        int[] crtc = new int[16];
        for (int i = 0; i < crtc.Length; i++)
            crtc[i] = (int)m.NativeCPCRegister(i);
        return new DebugSymbols(labels, comments, m.IsBasic10, m.PeekZ80(0xBB5A) == 0xCF, crtc, french)
        {
            Assistant = assistant ?? AssistantOptions.All,
        };
    }

    public bool Is464 { get; }
    public bool Firmware { get; }
    /// <summary>What the assistant tells: the firmware, the variables of the system and the screen, the hardware.</summary>
    public AssistantOptions Assistant { get; init; } = AssistantOptions.All;
    public bool French { get; }
    /// <summary>The first byte of the screen (label SCREEN): page of the CRTC (&amp;C000...) plus its offset.</summary>
    public ushort ScreenStart { get; }
    public ushort ScreenPage { get; }
    public int ScreenOffset { get; }
    public int ScreenWidth { get; }
    public int ScreenRows { get; }
    public int ScreenRasters { get; }

    public const string ScreenLabel = "SCREEN";

    public string Text(string french, string english) => French ? french : english;

    /// <summary>The name of an address: a label of the user, an entry of the firmware, SCREEN; null: none.</summary>
    public string NameAt(ushort address)
    {
        if (_labels.TryGetValue(address, out string name))
            return name;
        if (Firmware && Assistant.Firmware && FirmwareCalls.Find(address, Is464) is FirmwareCall call)
            return call.Name;
        return Assistant.SystemVariables && address == ScreenStart ? ScreenLabel : null;
    }

    /// <summary>The label of the user at an address (null: none).</summary>
    public string UserLabel(ushort address) => _labels.TryGetValue(address, out string name) ? name : null;

    /// <summary>The first line of the comment of the user at an address (null: none).</summary>
    public string UserComment(ushort address) => _comments.TryGetValue(address, out string text) ? text : null;

    /// <summary>The entry of the firmware at an address (when the firmware is in the RAM).</summary>
    public FirmwareCall? FirmwareAt(ushort address) => Firmware && Assistant.Firmware ? FirmwareCalls.Find(address, Is464) : null;

    /// <summary>
    /// What an address holds: an entry of the firmware, a variable of the system, a place of the screen; null when
    /// nothing is known.
    /// </summary>
    public string Describe(ushort address)
    {
        if (FirmwareAt(address) is FirmwareCall call)
            return call.Name.Replace('_', ' ') + " : " + (French ? call.French : call.English);
        if (!Assistant.SystemVariables)
            return null;
        if (Firmware && address >= 0xA000 && address < 0xC000
            && SystemVariables.Find(address, Is464, out int offset) is SystemVariable v)
            return (French ? v.French : v.English) + (offset > 0 ? $" (+{offset})" : "");
        return DescribeScreen(address);
    }

    /// <summary>A byte of the screen that is shown (in the rows of the CRTC).</summary>
    public bool IsShown(ushort address)
    {
        if ((address & 0xC000) != ScreenPage || ScreenRasters != 8 || ScreenWidth <= 0)
            return false;
        return (((address & 0x7FF) - ScreenOffset) & 0x7FF) / ScreenWidth < ScreenRows;
    }

    /// <summary>The place of a byte of the screen: row and column of the characters, line in the character.</summary>
    public string DescribeScreen(ushort address)
    {
        if ((address & 0xC000) != ScreenPage)
            return null;
        if (ScreenRasters != 8 || ScreenWidth <= 0)
            return Text("mémoire vidéo", "video memory");
        int raster = (address & 0x3FFF) >> 11;
        int inBlock = ((address & 0x7FF) - ScreenOffset) & 0x7FF;
        int row = inBlock / ScreenWidth, column = inBlock % ScreenWidth;
        if (row >= ScreenRows)
            return Text("mémoire vidéo (zone non affichée)", "video memory (not shown)");
        return Text($"écran : ligne {row}, octet {column}, trait {raster} du caractère",
                    $"screen: row {row}, byte {column}, line {raster} of the character");
    }
}
