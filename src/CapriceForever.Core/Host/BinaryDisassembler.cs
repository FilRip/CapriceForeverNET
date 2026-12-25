// CapriceForever.Core - Disassembly of a binary file (Outils > Désassembler un binaire): the z80dasm of the original
// on the bytes of the file, placed at its start address (not in the memory of the CPC).
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace CapriceForever.Core.Host;

public static unsafe class BinaryDisassembler
{
    /// <summary>Bytes disassembled and their address, for <see cref="Read"/>.</summary>
    [ThreadStatic] static byte[] t_data;
    [ThreadStatic] static ushort t_origin;

    static byte Read(tNativeCPC* cpc, uint address)
    {
        int i = (ushort)(address - t_origin);
        return i < t_data.Length ? t_data[i] : (byte)0;
    }

    /// <summary>
    /// The instructions of <paramref name="data"/> (at most 64 KB) placed at <paramref name="origin"/>. An instruction
    /// that would go past the end of the data is given as bytes ("db").
    /// </summary>
    public static List<CpcMachine.DasmLine> Disassemble(byte[] data, ushort origin)
    {
        int length = Math.Min(data.Length, 0x10000);
        List<CpcMachine.DasmLine> lines = [];
        t_data = data;
        t_origin = origin;
        try
        {
            TZ80dasmParam p = default;
            p.NativeCPC = (tNativeCPC*)1;          // not read (DummyZ80: no register shown), must only not be null
            p.ReadFunction = &Read;
            p.StartAddress = 0;
            p.DummyZ80 = 1;
            int offset = 0;
            while (offset < length)
            {
                ushort address = (ushort)(origin + offset);
                uint next = Native.Z80dasmDecodeInstruction(address, &p);
                int size = (int)((next - address) & 0xFFFF);
                if (size <= 0 || size > 4)
                    size = 1;
                if (offset + size > length)
                {
                    // the last bytes: not a whole instruction
                    for (; offset < length; offset++)
                        lines.Add(new CpcMachine.DasmLine((ushort)(origin + offset), 1, data[offset].ToString("X2"), $"db   #{data[offset]:X2}"));
                    break;
                }
                lines.Add(new CpcMachine.DasmLine(address, size,
                    Marshal.PtrToStringAnsi((nint)p.MachineCode)?.Trim() ?? "",
                    Marshal.PtrToStringAnsi((nint)p.Instruction)?.Trim() ?? ""));
                offset += size;
            }
        }
        finally
        {
            t_data = null;
        }
        return lines;
    }

    /// <summary>
    /// One instruction at <paramref name="address"/> of a whole memory of 64 KB (<paramref name="memory"/>: 65536
    /// bytes), for the assistant (Outils > Disquette > Désassembler: the bytes of the sector in the memory of the CPC).
    /// </summary>
    public static CpcMachine.DasmLine DisassembleAt(byte[] memory, ushort address)
    {
        t_data = memory;
        t_origin = 0;
        try
        {
            TZ80dasmParam p = default;
            p.NativeCPC = (tNativeCPC*)1;
            p.ReadFunction = &Read;
            p.StartAddress = 0;
            p.DummyZ80 = 1;
            uint next = Native.Z80dasmDecodeInstruction(address, &p);
            int size = (int)((next - address) & 0xFFFF);
            if (size <= 0 || size > 4)
                size = 1;
            return new CpcMachine.DasmLine(address, size,
                Marshal.PtrToStringAnsi((nint)p.MachineCode)?.Trim() ?? "",
                Marshal.PtrToStringAnsi((nint)p.Instruction)?.Trim() ?? "");
        }
        finally
        {
            t_data = null;
        }
    }
}
