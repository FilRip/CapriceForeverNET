// CapriceForever.Core - Where the lightguns and the lightpen aim: measured while the engine draws the frame.
// The mouse gives a pixel of the image (x 0-767, line 0-271). While the engine draws the lines around it, the
// characters of the CRTC are noted (their address MA, their column char_count, the pixels they cover); after the
// frame:
// - the lightpen (it touches the screen): the address of the character under the pixel, plus the delay of the pen
//   and of the CRTC (2 characters), in R16/R17;
// - the Magnum Light Phaser: its sensor sees a disc around the aim, and the beam goes down the screen: it fires on the
//   first bright pixel of the disc, in the order of the beam (on a bright background, above the aim: the programs
//   expect it, like the menu of the Magnum disc, which takes the row 2 to 3 rows above the text aimed at). The
//   address of the character there, plus the delay of the gun and of the CRTC (2 characters), is latched in R16/R17.
//   No bright pixel: nothing latched (the last value stays);
// - the GunStick and the West Phaser (they watch the beam on the column aimed at): the column of the character under
//   the pixel.
// So the aim is right whatever the CRTC does (overscan, other origins, splits), which the formula of the original
// (from R0, R2, R4, R7: TEmulator.cpp) only estimates; the formula still gives the values until a frame is measured.
namespace CapriceForever.Core.Host;

public unsafe partial class CpcMachine
{
    const int MagnumRadius = 16;           // the disc seen by the Magnum, in lines (2 rows of characters)
    const int MagnumThreshold = 128;       // a bright pixel: mean of R, G, B
    const int LightpenDelayChars = 2;      // what the latched address is ahead of the character seen
    const int ProbeMaxChars = 80;

    int _probeX = -1, _probeY = -1;       // pixel aimed at (-1: none)
    int _probeTop, _probeBottom;          // the lines watched
    // for each line watched: the characters drawn (the pixel after their last one, MA, char_count, start address)
    int[] _probeCount = [];
    int[,] _probeEnd = new int[0, 0];
    uint[,] _probeMa = new uint[0, 0], _probeChar = new uint[0, 0], _probeStart = new uint[0, 0];
    uint[] _probeRa = [];                 // the raster line of the CRTC (in the character row) of each line watched

    /// <summary>The pixel aimed at in the image (768 x 272); -1: none.</summary>
    void SetLightgunProbe(int x, int y)
    {
        _probeX = x;
        _probeY = y;
    }

    int ProbeRadius => _mouseDevice == CpcMouseDevice.MagnumLightPhaser ? MagnumRadius : 0;

    /// <summary>A character drawn on a line watched (hook in the video engines, before the column moves on).</summary>
    internal static void OnLightgunProbe(tNativeCPC* cpc)
    {
        CpcMachine m = _running;
        if (m == null)
            return;
        tVDU* vdu = cpc->VDU;
        int line = vdu->scrln - m._probeTop;
        if (line < 0 || line >= m._probeCount.Length)
            return;
        int n = m._probeCount[line];
        if (n >= ProbeMaxChars)
            return;
        tCRTC* crtc = cpc->CRTC;
        m._probeEnd[line, n] = (int)(vdu->scr_pos - vdu->scr_base);
        m._probeMa[line, n] = crtc->addr + crtc->char_count;
        m._probeChar[line, n] = crtc->char_count;
        m._probeStart[line, n] = crtc->start_addr;
        m._probeRa[line] = crtc->raster_count;
        m._probeCount[line] = n + 1;
    }

    /// <summary>Before a frame: the lines watched by the engine.</summary>
    void StartLightgunProbe()
    {
        bool aiming = _probeX >= 0 && IsAimingDevice;
        if (!aiming && _pickY < 0)
        {
            Native.LightgunProbeTop = Native.LightgunProbeBottom = -1;
            return;
        }
        // a point of the screen picked (CpcMachine.ScreenPick.cs): its line, when no device aims
        _probeTop = aiming ? System.Math.Max(0, _probeY - ProbeRadius) : _pickY;
        _probeBottom = aiming ? System.Math.Min(Native.CPC_VISIBLE_SCR_HEIGHT - 1, _probeY + ProbeRadius) : _pickY;
        int lines = _probeBottom - _probeTop + 1;
        if (_probeCount.Length != lines)
        {
            _probeCount = new int[lines];
            _probeEnd = new int[lines, ProbeMaxChars];
            _probeMa = new uint[lines, ProbeMaxChars];
            _probeChar = new uint[lines, ProbeMaxChars];
            _probeStart = new uint[lines, ProbeMaxChars];
            _probeRa = new uint[lines];
        }
        else
            System.Array.Clear(_probeCount);
        Native.LightgunProbeTop = _probeTop;
        Native.LightgunProbeBottom = _probeBottom;
    }

    bool IsAimingDevice => _mouseDevice is CpcMouseDevice.Lightpen or CpcMouseDevice.MagnumLightPhaser
        or CpcMouseDevice.GunStick or CpcMouseDevice.WestPhaser;

    /// <summary>The character drawn at a pixel of a line watched: its index, -1 when none.</summary>
    int ProbeCharAt(int line, int x)
    {
        int l = line - _probeTop;
        if (l < 0 || l >= _probeCount.Length)
            return -1;
        for (int i = 0; i < _probeCount[l]; i++)
        {
            if (_probeEnd[l, i] > x)
                return i;
        }
        return -1;
    }

    /// <summary>After a frame: the values measured replace those of the formula.</summary>
    void ApplyLightgunProbe()
    {
        if (Native.LightgunProbeTop < 0)
            return;
        Native.LightgunProbeTop = Native.LightgunProbeBottom = -1;
        ApplyScreenPick();
        if (_probeX < 0 || !IsAimingDevice)
            return;
        tNativeCPC* cpc = NativeCPC;
        switch (_mouseDevice)
        {
            case CpcMouseDevice.Lightpen:
                LatchLightpen(_probeY, ProbeCharAt(_probeY, _probeX), LightpenDelayChars);
                break;
            case CpcMouseDevice.MagnumLightPhaser:
                if (_lightgunPressed && FirstBrightPixel() is (int line, int x))
                    LatchLightpen(line, ProbeCharAt(line, x), LightpenDelayChars);
                break;
            case CpcMouseDevice.GunStick:
            case CpcMouseDevice.WestPhaser:
                if (_mouseDevice == CpcMouseDevice.WestPhaser || _lightgunPressed)
                {
                    int i = ProbeCharAt(_probeY, _probeX);
                    if (i >= 0)
                        cpc->lightgun_x_pos = _probeChar[_probeY - _probeTop, i];
                }
                break;
        }
    }

    void LatchLightpen(int line, int i, int delay)
    {
        if (i < 0)
            return;
        int l = line - _probeTop;
        NativeCPC->CRTC->lpen_offset = (uint)(_probeMa[l, i] + delay - _probeStart[l, i]) & 0x3FFF;
    }

    /// <summary>
    /// The first bright pixel of the disc seen by the Magnum, in the order of the beam (lines from the top, pixels
    /// from the left); null when the disc is dark. The image is 768 pixels for about 4/3 × 272 lines × 2: a line is
    /// 2 pixels high.
    /// </summary>
    (int Line, int X)? FirstBrightPixel()
    {
        uint* screen = ScreenBits;
        for (int line = _probeTop; line <= _probeBottom; line++)
        {
            int dy = 2 * (line - _probeY);
            int r = 2 * MagnumRadius;
            int half = (int)System.Math.Sqrt(System.Math.Max(0, r * r - dy * dy));
            int x0 = System.Math.Max(0, _probeX - half), x1 = System.Math.Min(ScreenWidth - 1, _probeX + half);
            uint* row = screen + line * ScreenWidth;
            for (int x = x0; x <= x1; x++)
            {
                uint c = row[x];
                int intensity = (int)((c & 0xFF) + ((c >> 8) & 0xFF) + ((c >> 16) & 0xFF)) / 3;
                if (intensity >= MagnumThreshold)
                    return (line, x);
            }
        }
        return null;
    }
}
