// CapriceForever.Core - A point of the screen picked with the target of a window (Gate Array, graphics explorer):
// its line in the image gives the palette of that part of the screen (CpcMachine.PaletteLines.cs), and the
// character the CRTC draws there, measured while the engine draws the next frame (as the lightpen:
// CpcMachine.LightgunProbe.cs), gives its address in memory.
namespace CapriceForever.Core.Host;

public unsafe partial class CpcMachine
{
    int _pickX = -1, _pickY = -1;          // the pixel picked, waiting for a frame (-1: none)
    long _pickNumber;

    ScreenPick _markedPick;

    /// <summary>The point shown in the window of the Gate Array (its line, its address, the colours there).</summary>
    public void MarkScreenPick(ScreenPick pick) => _markedPick = pick;

    /// <summary>The last point of the screen picked, once measured (null: none yet).</summary>
    public ScreenPick LastScreenPick { get; private set; }

    /// <summary>
    /// A point of the image picked (0 to 1 across and down, as the mouse): measured during the next frame, then in
    /// <see cref="LastScreenPick"/> (its number is the one returned).
    /// </summary>
    public long PickScreen(double x, double y)
    {
        _pickX = System.Math.Clamp((int)(x * Native.CPC_SCR_WIDTH), 0, Native.CPC_SCR_WIDTH - 1);
        _pickY = System.Math.Clamp((int)(y * Native.CPC_VISIBLE_SCR_HEIGHT), 0, Native.CPC_VISIBLE_SCR_HEIGHT - 1);
        return ++_pickNumber;
    }

    /// <summary>After a frame: the point picked, its address (the character drawn there) and its palette.</summary>
    void ApplyScreenPick()
    {
        if (_pickY < 0 || _pickY < _probeTop || _pickY > _probeBottom)
            return;
        int line = _pickY, x = _pickX;
        _pickX = _pickY = -1;
        int address = -1;
        int i = ProbeCharAt(line, x);
        if (i >= 0)
        {
            int l = line - _probeTop;
            int left = i > 0 ? _probeEnd[l, i - 1] : System.Math.Max(0, _probeEnd[l, i] - 16);
            int width = System.Math.Max(1, _probeEnd[l, i] - left);
            uint ma = _probeMa[l, i], ra = _probeRa[l];
            // a character of the CRTC: 2 bytes, at MA13-12, RA2-0, MA9-0 (the address bits of the Gate Array)
            int first = (int)(((ma & 0x3000) << 2) | ((ra & 7) << 11) | ((ma & 0x3FF) << 1));
            address = (first + System.Math.Clamp((x - left) * 2 / width, 0, 1)) & 0xFFFF;
        }
        System.Collections.Generic.List<PaletteSpan> spans = PaletteSpans();
        int span = spans.FindIndex(s => line >= s.FirstLine && line <= s.LastLine);
        LastScreenPick = new ScreenPick(_pickNumber, line, address, spans.Count > 1 ? span : -1);
    }
}
