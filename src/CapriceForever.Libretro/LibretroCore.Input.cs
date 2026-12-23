// The input of the core: the keyboard of the PC on that of the CPC (RetroKeyboard, read every frame), and the
// controllers of the ports 1 and 2 of RetroArch as the joysticks 0 and 1 of the CPC. Each port is "Joystick" (the
// RetroPad: the cross, B = fire 1, A = fire 2) or "Keyboard only" (the RetroPad not read: the keys of the PC that
// RetroArch gives to the RetroPad, the arrows for instance, are then only the keys of the CPC).
using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace CapriceForever.Libretro;

public static unsafe partial class LibretroCore
{
    // RETRO_DEVICE_*
    const uint DeviceNone = 0, DeviceJoypad = 1, DeviceKeyboard = 3;
    // RETRO_DEVICE_ID_JOYPAD_*
    const uint PadB = 0, PadUp = 4, PadDown = 5, PadLeft = 6, PadRight = 7, PadA = 8;

    static readonly uint[] _portDevice = [DeviceJoypad, DeviceJoypad];
    static readonly bool[] _pressed = new bool[256];      // matrix keys pressed by the core (keyboard, joysticks)
    static readonly bool[] _wanted = new bool[256];

    /// <summary>The types of controller of the ports 1 and 2 (RETRO_ENVIRONMENT_SET_CONTROLLER_INFO).</summary>
    static readonly RetroControllerInfo* ControllerInfo = MakeControllerInfo();

    static RetroControllerInfo* MakeControllerInfo()
    {
        RetroControllerDescription* types = (RetroControllerDescription*)NativeMemory.AllocZeroed(2, (nuint)sizeof(RetroControllerDescription));
        types[0] = new RetroControllerDescription { Desc = Utf8("Joystick"), Id = DeviceJoypad };
        types[1] = new RetroControllerDescription { Desc = Utf8("Keyboard only"), Id = DeviceNone };
        RetroControllerInfo* info = (RetroControllerInfo*)NativeMemory.AllocZeroed(3, (nuint)sizeof(RetroControllerInfo));
        info[0] = new RetroControllerInfo { Types = types, NumTypes = 2 };
        info[1] = new RetroControllerInfo { Types = types, NumTypes = 2 };
        return info;                                       // ended by { NULL, 0 }
    }

    /// <summary>The names of the buttons (RETRO_ENVIRONMENT_SET_INPUT_DESCRIPTORS).</summary>
    static readonly RetroInputDescriptor* InputDescriptors = MakeInputDescriptors();

    static RetroInputDescriptor* MakeInputDescriptors()
    {
        (uint Id, string Name)[] buttons = [(PadUp, "Up"), (PadDown, "Down"), (PadLeft, "Left"), (PadRight, "Right"), (PadB, "Fire 1"), (PadA, "Fire 2")];
        RetroInputDescriptor* d = (RetroInputDescriptor*)NativeMemory.AllocZeroed((nuint)(2 * buttons.Length + 1), (nuint)sizeof(RetroInputDescriptor));
        int i = 0;
        for (uint port = 0; port < 2; port++)
            foreach ((uint id, string name) in buttons)
                d[i++] = new RetroInputDescriptor { Port = port, Device = DeviceJoypad, Index = 0, Id = id, Description = Utf8($"Joystick {port + 1} {name}") };
        return d;                                          // ended by a descriptor without description
    }

    [UnmanagedCallersOnly(EntryPoint = "retro_set_controller_port_device", CallConvs = [typeof(CallConvCdecl)])]
    public static void SetControllerPortDevice(uint port, uint device)
    {
        if (port < 2)
            _portDevice[port] = device;
    }

    /// <summary>The keyboard and the joysticks read, the keys of the CPC pressed and released.</summary>
    static void Input()
    {
        if (_inputPoll == null || _inputState == null)
            return;
        _inputPoll();
        Array.Clear(_wanted);
        foreach ((int key, byte cpc) in RetroKeyboard.Map)
            if (_inputState(0, DeviceKeyboard, 0, (uint)key) != 0)
                _wanted[cpc] = true;
        for (int port = 0; port < 2; port++)
        {
            if ((_portDevice[port] & 0xFF) != DeviceJoypad)
                continue;
            Pad(port, PadUp, RetroKeyboard.JoyUp);
            Pad(port, PadDown, RetroKeyboard.JoyDown);
            Pad(port, PadLeft, RetroKeyboard.JoyLeft);
            Pad(port, PadRight, RetroKeyboard.JoyRight);
            Pad(port, PadB, RetroKeyboard.JoyFire1);
            Pad(port, PadA, RetroKeyboard.JoyFire2);
        }
        for (int code = 0; code < 256; code++)
        {
            if (_wanted[code] == _pressed[code])
                continue;
            _pressed[code] = _wanted[code];
            if (_wanted[code])
                _machine.PressMatrixKey((ushort)code);
            else
                _machine.ReleaseMatrixKey((ushort)code);
        }

        static void Pad(int port, uint id, int bit)
        {
            if (_inputState((uint)port, DeviceJoypad, 0, id) != 0)
                _wanted[RetroKeyboard.Joystick(port, bit)] = true;
        }
    }

    /// <summary>A new machine: no key pressed by the core.</summary>
    static void ReleaseKeys() => Array.Clear(_pressed);
}
