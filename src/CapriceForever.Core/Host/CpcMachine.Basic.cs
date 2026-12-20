// CapriceForever.Core - Locomotive BASIC in the memory of the machine (Outils > Débogueur BASIC): see BasicInspector.
using System;
using System.Collections.Generic;
using CapriceForever.Core.Disk;

namespace CapriceForever.Core.Host;

public sealed unsafe partial class CpcMachine
{
    /// <summary>Byte of the RAM where the Z80 writes at this address (the memory of BASIC, whatever ROM is mapped).</summary>
    public byte PeekWrite(ushort address) => NativeCPC == null ? (byte)0 : Native.Engine_ReadBankedWrite(NativeCPC, address);

    /// <summary>BASIC 1.0 (CPC 464): the version byte of the ROM 0 header is 0 (BASIC 1.1: 1 or more).</summary>
    public bool IsBasic10
    {
        get
        {
            if (NativeCPC == null || NativeCPC->memmap_ROM == null)
                return false;
            byte* rom = NativeCPC->memmap_ROM[0];
            if (rom == null || rom[0] != 0x80)
                return _settings.CPCDevice is Native.CPC_MODEL_464_UK or Native.CPC_MODEL_464_FR or Native.CPC_MODEL_464_SP;
            return rom[2] == 0;
        }
    }

    /// <summary>Characters shown as those of the keyboard of the machine (French: é è à ç ù...).</summary>
    public BasicCharset DefaultBasicCharset => _settings.CPCDevice switch
    {
        Native.CPC_MODEL_464_FR or Native.CPC_MODEL_6128_FR or Native.PLUS_MODEL_464_FR or Native.PLUS_MODEL_6128_FR => BasicCharset.French,
        Native.CPC_MODEL_464_SP or Native.CPC_MODEL_6128_SP or Native.PLUS_MODEL_464_SP or Native.PLUS_MODEL_6128_SP => BasicCharset.Spanish,
        _ => BasicCharset.English,
    };

    /// <summary>Variables, arrays, free memory and line being run.</summary>
    public BasicSnapshot InspectBasic(BasicCharset charset) => BasicInspector.Read(a => PeekWrite((ushort)a), IsBasic10, charset);

    /// <summary>The program in memory as text.</summary>
    public List<BasicLine> ListBasic(BasicCharset charset) => BasicInspector.ListProgram(a => PeekWrite((ushort)a), charset);

    /// <summary>
    /// A BASIC file of a disk put in memory at its address (as LOAD; a protected program is deciphered), then the
    /// pointers of BASIC set for it, so that it can be listed and run. Returns an error message, or null.
    /// </summary>
    public string LoadBasicFromDisk(DiskDrive drive, string fileName)
    {
        AmsdosFileSystem fs = OpenFileSystem(drive);
        if (fs == null)
            return Lang.T("Basic.NoAMSDOSDiskDrive");
        AmsdosFile file = null;
        foreach (AmsdosFile f in fs.Files)
            if (string.Equals(f.FullName, fileName, StringComparison.OrdinalIgnoreCase))
            {
                file = f;
                break;
            }
        if (file == null)
            return Lang.F("Basic.FileNotFound", fileName);
        AmsdosHeader header = fs.ReadHeader(file);
        byte[] data = fs.ReadFile(file, false);
        int load = header?.Load ?? 0x0170;
        int length = header?.Length ?? data.Length;
        bool protectedBasic = header != null && (header.Type & 0x0F) == 1;
        if (protectedBasic)
            data = TapeToDisk.ProtectForDisk(data);    // the same XOR deciphers a protected program
        length = Math.Min(length, data.Length);
        if (load + length > 0xA600)
            return Lang.T("Basic.FileDoesNotFitMemory");
        for (int i = 0; i < length; i++)
            Native.Engine_WriteBankedWrite(NativeCPC, (uint)(load + i), data[i]);
        bool basicFile = header == null || (header.Type & 0x0E) == 0;
        if (basicFile && load == 0x0170)
        {
            // pointers of BASIC: end of the program, variables, arrays and free memory after it
            int end = load + length;
            bool b10 = IsBasic10;
            void SetW(int a, int v)
            {
                Native.Engine_WriteBankedWrite(NativeCPC, (uint)a, (byte)v);
                Native.Engine_WriteBankedWrite(NativeCPC, (uint)a + 1, (byte)(v >> 8));
            }
            SetW(b10 ? 0xAE83 : 0xAE66, end);
            SetW(b10 ? 0xAE85 : 0xAE68, end);
            SetW(b10 ? 0xAE87 : 0xAE6A, end);
            SetW(b10 ? 0xAE89 : 0xAE6C, end);
            // no variable left (heads of the lists: A to Z, DEF FN, the three kinds of arrays), as after NEW
            for (int i = 0; i < 30 * 2; i++)
                Native.Engine_WriteBankedWrite(NativeCPC, (uint)((b10 ? 0xADD0 : 0xADB7) + i), 0);
        }
        return null;
    }
}
