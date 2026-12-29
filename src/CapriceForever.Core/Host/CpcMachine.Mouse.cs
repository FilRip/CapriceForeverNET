// CapriceForever.Core - The PC mouse used as a CPC peripheral (Caprice Forever "Mouse as..." menu):
// Symbiface II mouse, AMX mouse, Multiplay mouse (port A), lightpen, Magnum Light Phaser, GunStick, West Phaser.
// Same logic as TEmulator.cpp / TFormMain.cpp of the original; the engine does the rest (CRTC R16/R17,
// beam detection on the drawn pixels, joystick lines).
namespace CapriceForever.Core.Host;

public unsafe partial class CpcMachine
{
    // Keys.h of the original (Windows version)
    const byte KbdJ0Up = 0x90, KbdJ0Down = 0x91, KbdJ0Fire1 = 0x94, KbdJ0Fire2 = 0x95, KbdJ0Spare = 0x96;
    const int WestPhaserTrigDuration = 20, WestPhaserTrigDelay = 0, WestPhaserYRadius = 3, WestPhaserSensitivity = 224, WestPhaserBeamDuration = 10;
    const int GunStickTrigDuration = 0, GunStickTrigDelay = 40, GunStickYRadius = 0, GunStickSensitivity = 128, GunStickBeamDuration = 100;
    const ulong ClockPerMs = 4000, ClockPerUs = 4;          // Z80 at 4 MHz

    CpcMouseDevice _mouseDevice;
    bool _lightgunPressed;           // Magnum / GunStick: the position follows the mouse while the trigger is held
    bool _westPhaserTriggerEnd;      // West Phaser: the trigger is released after 20 ms

    public CpcMouseDevice MouseDevice => _mouseDevice;

    /// <summary>Offset of the lightpen from the start of the screen (what R16/R17 add to R12/R13).</summary>
    public uint LightpenOffset => NativeCPC->CRTC->lpen_offset;

    static uint RowMask(byte key) => (byte)~(1 << (key & 7));

    /// <summary>Connects the device driven by the mouse (None: the mouse is only a mouse).</summary>
    void SetMouseDeviceCore(CpcMouseDevice device)
    {
        Unplug();
        _mouseDevice = device;
        Plug();
        UpdateSymbifacePorts();
    }

    /// <summary>The device is connected again (new machine, snapshot loaded).</summary>
    public void ReapplyMouseDevice()
    {
        Plug();
        UpdateSymbifacePorts();
    }

    void Plug()
    {
        tNativeCPC* cpc = NativeCPC;
        _lightgunPressed = false;
        switch (_mouseDevice)
        {
            case CpcMouseDevice.MagnumLightPhaser:
                cpc->lightgun_random_crtc = 1;
                break;
            case CpcMouseDevice.WestPhaser:
                cpc->lightgun_beam_detect = 1;
                cpc->lightgun_y_radius = WestPhaserYRadius;
                cpc->lightgun_sensitivity = WestPhaserSensitivity;
                cpc->lightgun_beam_key_mask = RowMask(KbdJ0Up);
                cpc->lightgun_trigger_delay = cpc->timer_from_reset + ClockPerMs * WestPhaserTrigDelay;
                cpc->lightgun_beam_duration = (uint)(ClockPerUs * WestPhaserBeamDuration);
                break;
            case CpcMouseDevice.Amx:
                cpc->amx_mouse_active = 1;
                cpc->amx_mouse_reset = 1;
                break;
            case CpcMouseDevice.Symbiface:
                cpc->symbiface_mouse_active = 1;
                cpc->symbiface_mouse_reset = 1;
                break;
            case CpcMouseDevice.Multiplay:
                cpc->multiplay_mouse_A_active = 1;
                cpc->multiplay_mouse_reset = 1;
                break;
        }
    }

    void Unplug()
    {
        tNativeCPC* cpc = NativeCPC;
        switch (_mouseDevice)
        {
            case CpcMouseDevice.MagnumLightPhaser:
                cpc->lightgun_random_crtc = 0;
                break;
            case CpcMouseDevice.GunStick:
                cpc->lightgun_beam_detect = 0;
                ReleaseMatrixKey(KbdJ0Fire1);
                break;
            case CpcMouseDevice.WestPhaser:
                cpc->lightgun_beam_detect = 0;
                ReleaseMatrixKey(KbdJ0Fire2);
                _westPhaserTriggerEnd = false;
                break;
            case CpcMouseDevice.Amx:
                cpc->amx_mouse_active = 0;
                ReleaseMatrixKey(KbdJ0Fire1);
                ReleaseMatrixKey(KbdJ0Fire2);
                ReleaseMatrixKey(KbdJ0Spare);
                break;
            case CpcMouseDevice.Symbiface:
                cpc->symbiface_mouse_active = 0;
                break;
            case CpcMouseDevice.Multiplay:
                cpc->multiplay_mouse_A_active = 0;
                cpc->multiplay_mouse_state = 0;
                break;
        }
        _lightgunPressed = false;
        // a beam seen just before keeps the joystick line masked as long as the counter runs: stopped here
        cpc->lightgun_counter = 0;
    }

    /// <summary>
    /// Mouse moved. <paramref name="x"/> and <paramref name="y"/> go from 0 to 1 over the visible CPC screen
    /// (768 x 272 pixels of the screen buffer).
    /// </summary>
    void MouseMoveCore(double x, double y)
    {
        // the character under the pointer is measured while the frame is drawn (CpcMachine.LightgunProbe.cs)
        if (IsAimingDevice)
            SetLightgunProbe((int)(x * Native.CPC_SCR_WIDTH), (int)(y * Native.CPC_VISIBLE_SCR_HEIGHT));
        switch (_mouseDevice)
        {
            case CpcMouseDevice.Lightpen:
                LightpenMove((int)(x * Native.CPC_VISIBLE_SCR_WIDTH), (int)(y * Native.CPC_VISIBLE_SCR_HEIGHT));
                break;
            case CpcMouseDevice.MagnumLightPhaser:
                if (_lightgunPressed)
                    LightpenMove((int)(x * Native.CPC_VISIBLE_SCR_WIDTH), (int)(y * Native.CPC_VISIBLE_SCR_HEIGHT));
                break;
            case CpcMouseDevice.GunStick:
                if (_lightgunPressed)
                    PhaserMove((int)(x * Native.CPC_VISIBLE_SCR_WIDTH), (int)(y * Native.CPC_VISIBLE_SCR_HEIGHT));
                break;
            case CpcMouseDevice.WestPhaser:
                PhaserMove((int)(x * Native.CPC_VISIBLE_SCR_WIDTH), (int)(y * Native.CPC_VISIBLE_SCR_HEIGHT));
                break;
            case CpcMouseDevice.Amx:
                AmxMove((int)(x * Native.CPC_VISIBLE_SCR_WIDTH * 2), (int)(y * Native.CPC_VISIBLE_SCR_HEIGHT));
                break;
            case CpcMouseDevice.Symbiface:
                SymbifaceMove((int)(x * Native.CPC_VISIBLE_SCR_WIDTH * 2), (int)(y * Native.CPC_VISIBLE_SCR_HEIGHT));
                Rsf3MouseMove((int)(x * Native.CPC_VISIBLE_SCR_WIDTH * 2), (int)(y * Native.CPC_VISIBLE_SCR_HEIGHT));
                break;
            case CpcMouseDevice.Multiplay:
                MultiplayMove((int)(x * Native.CPC_VISIBLE_SCR_WIDTH * 2), (int)(y * Native.CPC_VISIBLE_SCR_HEIGHT));
                break;
        }
    }

    /// <summary>The mouse left the CPC screen: the mice start again from the next position.</summary>
    void MouseLeaveCore()
    {
        Rsf3MouseLeave();
        if (_mouseDevice == CpcMouseDevice.Amx)
            NativeCPC->amx_mouse_reset = 1;
        else if (_mouseDevice == CpcMouseDevice.Symbiface)
            NativeCPC->symbiface_mouse_reset = 1;
        else if (_mouseDevice == CpcMouseDevice.Multiplay)
            NativeCPC->multiplay_mouse_reset = 1;
    }

    void MouseButtonChangedCore(CpcMouseButton button, bool pressed, double x, double y)
    {
        tNativeCPC* cpc = NativeCPC;
        if (_mouseDevice == CpcMouseDevice.Symbiface)
            Rsf3MouseButton(button, pressed);
        switch (_mouseDevice)
        {
            case CpcMouseDevice.MagnumLightPhaser:
                if (pressed)
                {
                    _lightgunPressed = true;
                    MouseMove(x, y);
                    cpc->lightgun_random_crtc = 0;
                    cpc->lightgun_trigger_time = (uint)cpc->timer_from_reset;
                    cpc->signal_lightgun_trigger = 1;
                }
                else
                {
                    _lightgunPressed = false;
                    cpc->lightgun_random_crtc = 1;
                }
                break;
            case CpcMouseDevice.GunStick:
                if (pressed)
                {
                    _lightgunPressed = true;
                    MouseMove(x, y);
                    cpc->lightgun_beam_detect = 1;
                    cpc->lightgun_beam_key_mask = RowMask(KbdJ0Down);
                    cpc->lightgun_y_radius = GunStickYRadius;
                    cpc->lightgun_sensitivity = GunStickSensitivity;
                    cpc->lightgun_trigger_duration = GunStickTrigDuration;
                    cpc->lightgun_trigger_delay = cpc->timer_from_reset + ClockPerMs * GunStickTrigDelay;
                    cpc->lightgun_beam_duration = (uint)(ClockPerUs * GunStickBeamDuration);
                    cpc->lightgun_trigger_time = (uint)cpc->timer_from_reset;
                    PressMatrixKey(KbdJ0Fire1);
                    cpc->signal_lightgun_trigger = 1;
                }
                else
                {
                    _lightgunPressed = false;
                    cpc->lightgun_beam_detect = 0;
                    ReleaseMatrixKey(KbdJ0Fire1);
                }
                break;
            case CpcMouseDevice.WestPhaser:
                if (pressed)
                {
                    MouseMove(x, y);
                    cpc->lightgun_trigger_duration = (uint)(cpc->timer_from_reset + ClockPerMs * WestPhaserTrigDuration);
                    _westPhaserTriggerEnd = true;
                    cpc->lightgun_trigger_time = (uint)cpc->timer_from_reset;
                    PressMatrixKey(KbdJ0Fire2);
                    cpc->signal_lightgun_trigger = 1;
                }
                break;
            case CpcMouseDevice.Amx:
                {
                    byte key = button switch
                    {
                        CpcMouseButton.Right => KbdJ0Fire2,
                        CpcMouseButton.Middle => KbdJ0Spare,
                        _ => KbdJ0Fire1
                    };
                    if (pressed)
                        PressMatrixKey(key);
                    else
                        ReleaseMatrixKey(key);
                    break;
                }
            case CpcMouseDevice.Symbiface:
                {
                    uint bit = button switch
                    {
                        CpcMouseButton.Right => Native.SYMBIFACE_MOUSE_BUTTON_R,
                        CpcMouseButton.Middle => Native.SYMBIFACE_MOUSE_BUTTON_M,
                        _ => Native.SYMBIFACE_MOUSE_BUTTON_L,
                    };
                    cpc->symbiface_mouse_state |= Native.SYMBIFACE_MOUSE_STATUS;
                    if (pressed)
                        cpc->symbiface_mouse_state |= bit;
                    else
                        cpc->symbiface_mouse_state &= ~bit;
                    break;
                }
            case CpcMouseDevice.Multiplay:
                {
                    uint bit = button switch
                    {
                        CpcMouseButton.Right => Native.MULTIPLAY_MOUSE_BUTTON_R,
                        CpcMouseButton.Middle => Native.MULTIPLAY_MOUSE_BUTTON_M,
                        _ => Native.MULTIPLAY_MOUSE_BUTTON_L,
                    };
                    if (pressed)
                        cpc->multiplay_mouse_state |= bit;
                    else
                        cpc->multiplay_mouse_state &= ~bit;
                    break;
                }
        }
    }

    /// <summary>End of the West Phaser trigger (called by RunFrame).</summary>
    void CheckLightgunTrigger()
    {
        if (!_westPhaserTriggerEnd)
            return;
        tNativeCPC* cpc = NativeCPC;
        if ((uint)cpc->timer_from_reset > cpc->lightgun_trigger_duration)
        {
            ReleaseMatrixKey(KbdJ0Fire2);
            cpc->signal_lightgun_trigger_end = 1;
            _westPhaserTriggerEnd = false;
        }
    }

    // ------------------------------------------------------------------ TEmulator.cpp
    /// <summary>Lightpen / Magnum: address of the CRTC under the pointer (R16/R17).</summary>
    void LightpenMove(int offscreenX, int offscreenY)
    {
        tCRTC* crtc = NativeCPC->CRTC;
        byte r0 = (byte)crtc->registers[0], r1 = (byte)crtc->registers[1], r2 = (byte)crtc->registers[2];
        byte r4 = (byte)crtc->registers[4], r7 = (byte)crtc->registers[7], r9 = (byte)crtc->registers[9];
        byte hsw = (byte)crtc->hsw;
        ushort originX = (ushort)((r0 + 1) - (r2 + hsw) - 4);
        ushort originY = (ushort)((r4 + 1) - (r7 + 3));
        sbyte posY = (sbyte)((short)offscreenY / (r9 + 1) - (originY - 1));
        ushort offset = (ushort)((byte)(posY >= 0 ? posY : (r4 + 1) - posY) * r1 + (short)offscreenX / 8 - originX);
        crtc->lpen_offset = offset;
    }

    /// <summary>GunStick / West Phaser: character and line aimed at (the engine watches the beam there).</summary>
    void PhaserMove(int offscreenX, int offscreenY)
    {
        tCRTC* crtc = NativeCPC->CRTC;
        ushort originX = (ushort)((crtc->registers[0] + 1) - (crtc->registers[2] + (byte)crtc->hsw));
        NativeCPC->lightgun_x_pos = (uint)((short)offscreenX / 8 - originX);
        NativeCPC->lightgun_y_pos = (uint)(short)offscreenY;      // CRTC_ENGINE_V2
    }

    void AmxMove(int x, int y)
    {
        tNativeCPC* cpc = NativeCPC;
        if (cpc->amx_mouse_reset == 0)
        {
            cpc->amx_mouse_X_pulses += x - cpc->amx_mouse_last_pos_X;
            cpc->amx_mouse_Y_pulses += y - cpc->amx_mouse_last_pos_Y;
        }
        else
            cpc->amx_mouse_reset = 0;
        cpc->amx_mouse_last_pos_X = x;
        cpc->amx_mouse_last_pos_Y = y;
    }

    void SymbifaceMove(int x, int y)
    {
        tNativeCPC* cpc = NativeCPC;
        if (cpc->symbiface_mouse_reset == 0)
        {
            cpc->symbiface_mouse_X_offset += x - cpc->symbiface_mouse_last_pos_X;
            cpc->symbiface_mouse_Y_offset -= y - cpc->symbiface_mouse_last_pos_Y;
        }
        else
            cpc->symbiface_mouse_reset = 0;
        cpc->symbiface_mouse_last_pos_X = x;
        cpc->symbiface_mouse_last_pos_Y = y;
        cpc->symbiface_mouse_X_offset = System.Math.Clamp(cpc->symbiface_mouse_X_offset, Native.SYMBIFACE_MOUSE_MIN_OFFSET, Native.SYMBIFACE_MOUSE_MAX_OFFSET);
        cpc->symbiface_mouse_Y_offset = System.Math.Clamp(cpc->symbiface_mouse_Y_offset, Native.SYMBIFACE_MOUSE_MIN_OFFSET, Native.SYMBIFACE_MOUSE_MAX_OFFSET);
    }

    /// <summary>Multiplay mouse on port A (&amp;F990 buttons, &amp;F992/&amp;F993 moves since the last reading).</summary>
    void MultiplayMove(int x, int y)
    {
        tNativeCPC* cpc = NativeCPC;
        if (cpc->multiplay_mouse_reset == 0)
        {
            cpc->multiplay_mouse_X_offset += x - cpc->multiplay_mouse_last_pos_X;
            cpc->multiplay_mouse_Y_offset += y - cpc->multiplay_mouse_last_pos_Y;
        }
        else
            cpc->multiplay_mouse_reset = 0;
        cpc->multiplay_mouse_last_pos_X = x;
        cpc->multiplay_mouse_last_pos_Y = y;
        cpc->multiplay_mouse_X_offset = System.Math.Clamp(cpc->multiplay_mouse_X_offset, Native.MULTIPLAY_MOUSE_MIN_OFFSET, Native.MULTIPLAY_MOUSE_MAX_OFFSET);
        cpc->multiplay_mouse_Y_offset = System.Math.Clamp(cpc->multiplay_mouse_Y_offset, Native.MULTIPLAY_MOUSE_MIN_OFFSET, Native.MULTIPLAY_MOUSE_MAX_OFFSET);
    }
}
