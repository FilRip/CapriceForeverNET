// CapriceForever.Core - The colours of the Gate Array line by line: a program that changes its inks during the frame
// (raster: a palette for the top of the screen, another for the bottom...) has several palettes in one picture. The
// windows (Gate Array, graphics explorer) show the one of a part of the screen instead of the inks of the moment.
using System.Collections.Generic;
using System.Linq;

namespace CapriceForever.Core.Host;

public unsafe partial class CpcMachine
{
    /// <summary>Asked by a window: the changes of inks are noted (hook of the ports, as the breakpoints on a port).</summary>
    internal static bool PaletteLinesActive;
    static int _paletteLinesUsers;

    readonly int[] _palStart = new int[17];                 // the inks at the start of the frame being noted
    readonly List<(int Line, int Pen, int Hw)> _palChanges = [];
    int _palLine = int.MaxValue;
    long _palStartFrame;
    int[] _palDoneStart;                                     // the last whole frame noted
    List<(int Line, int Pen, int Hw)> _palDone;
    long _palDoneFrame = -1;

    /// <summary>A window shows the palettes of the lines (true) or no longer (false): the noting runs while one asks.</summary>
    public void WatchPaletteLines(bool on)
    {
        _paletteLinesUsers = System.Math.Max(0, _paletteLinesUsers + (on ? 1 : -1));
        PaletteLinesActive = _paletteLinesUsers > 0;
    }

    /// <summary>A write to the Gate Array (hook of the ports): a colour given to the selected pen, at the current line.</summary>
    void NotePaletteChange(ushort port, byte value)
    {
        if ((port >> 8 & 0xC0) != 0x40 || value >> 6 != 1)
            return;
        tGateArray* ga = NativeCPC->GateArray;
        int line = NativeCPC->VDU->scrln;
        if (line < _palLine)
        {
            // a new frame: the one noted is finished, this one starts with the inks of now (before the change)
            if (_palLine != int.MaxValue)
            {
                _palDoneStart = (int[])_palStart.Clone();
                _palDone = [.. _palChanges];
                _palDoneFrame = _palStartFrame;
            }
            for (int i = 0; i < 17; i++)
                _palStart[i] = (int)(ga->ink_values[i] & 31);
            _palChanges.Clear();
            _palStartFrame = FrameCount;
        }
        _palLine = line;
        _palChanges.Add((line, (int)(ga->pen & 31) == 16 ? 16 : (int)(ga->pen & 15), value & 31));
    }

    /// <summary>
    /// The palettes of the last whole frame, part by part of the screen: (first line, last line, 17 hardware colours:
    /// pens 0-15 then the border), the lines of the image shown (0-271, as the mouse and the captures). The
    /// changes close together (a whole palette sent takes a few lines) make one change. One part (the inks of now)
    /// when the program does not change its inks during the frame, or when nothing was noted lately.
    /// </summary>
    public List<PaletteSpan> PaletteSpans()
    {
        tGateArray* ga = NativeCPC->GateArray;
        int[] now = new int[17];
        for (int i = 0; i < 17; i++)
            now[i] = (int)(ga->ink_values[i] & 31);
        int lines = Native.CPC_VISIBLE_SCR_HEIGHT;
        if (_palDone == null || FrameCount - _palDoneFrame > 3)
            return [new PaletteSpan(0, lines - 1, now)];
        List<PaletteSpan> spans = [];
        int[] state = (int[])_palDoneStart.Clone();
        int first = 0, last = -100;
        foreach ((int noted, int pen, int hw) in _palDone)
        {
            int line = System.Math.Clamp(noted, 0, lines - 1);       // above the image (VSYNC...): its first line
            if (line - last > 4 && line > first && line < lines - 1)
            {
                spans.Add(new PaletteSpan(first, line - 1, (int[])state.Clone()));
                first = line;
            }
            state[pen] = hw;
            last = line;
        }
        spans.Add(new PaletteSpan(first, lines - 1, (int[])state.Clone()));
        // two neighbours with the same colours: one part
        List<PaletteSpan> merged = [];
        foreach (PaletteSpan s in spans)
        {
            if (merged.Count > 0 && merged[^1].Hw.SequenceEqual(s.Hw))
                merged[^1] = merged[^1] with { LastLine = s.LastLine };
            else
                merged.Add(s);
        }
        return merged;
    }

    /// <summary>
    /// The colours of a part of the screen (<see cref="PaletteSpans"/>, index <paramref name="span"/>) as the windows
    /// show them: 16 RGB colours, 16 hardware colours, the border. Those of now when the index is out of the list (-1).
    /// </summary>
    public (int[] Rgb, int[] Hw, int Border) PaletteOfSpan(int span)
    {
        List<PaletteSpan> spans = span >= 0 ? PaletteSpans() : null;
        if (spans == null || span >= spans.Count || spans.Count < 2)
            return (GetPenColours(), GetPenHardwareColours(), BorderHardwareColour);
        int[] hw = spans[span].Hw[..16];
        return (hw.Select(h => HardwareColors[h]).ToArray(), hw, spans[span].Hw[16]);
    }
}
