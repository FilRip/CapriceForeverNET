// CapriceForever.Core - Cartridges of more than 512 KB for the CPC+ / GX4000, whose program changes the 512 KB the
// Plus sees (its cartridge port has 19 address lines: 32 pages of 16 KB):
//   - XPR (RIFF form "CXME", as RASM writes it: BUILDCPR EXTENDED): an NBBK chunk (2 bytes, high byte first: the
//     banks of one block, 1 to 32) and one chunk a 16 KB bank named 'C','X', bank high, bank low (up to 256 banks,
//     4 MB). The program picks the block with a read of bank 0 at &3FFF - block: this read gives the byte of the old
//     block, the next ones those of the new block; a block past the end changes nothing; a block of less than 32
//     banks is followed by the banks after it in the file;
//   - extended CPR (RIFF "AMS!" with chunks cb32 to cb95, up to 1.5 MB): the same switch, blocks of 32 banks;
//   - CRO ("Containers ROms", RIFF form "CRO ", Logon-System): groups (GRRO: GNUM number, GLBL label, GMSK address
//     mask, ROM chunks of RPHY page, RDT data...). A group is a window of 32 pages: the cartridge address ANDed with
//     GMSK, plus the place of the group (its pages one after the other, holes reading 0). The first group of the file
//     is the one at the start; the program changes it with reads only, from RAM: &133C then &25C4 (no other read of
//     the cartridge between them), then &0010 (select: the low byte of the address of the next read is the GNUM) or
//     &0011 (query: the next two reads give the GNUM, then the status 0 OK, 1 unknown group, 2 no CRO). These are
//     the commands proposed for the PicoGX in the integration guide of the CRO format.
// The window (the 32 pages the Plus sees) is copied into the pages of the machine when the block or group changes.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace CapriceForever.Core.Host;

public sealed class CartridgeImage
{
    public const int Pages = 32;
    const int Page = 16384;

    /// <summary>"XPR", "CPR" (extended) or "CRO".</summary>
    public string Format { get; private init; }

    /// <summary>The 32 pages the Plus sees now (the start: the first block, the first group).</summary>
    public byte[][] Window { get; } = new byte[Pages][];

    /// <summary>Number of blocks (XPR, extended CPR) or of groups (CRO).</summary>
    public int Count => _groups?.Count ?? _blocks;

    /// <summary>The block or the group the Plus sees now (its index, 0 for the first).</summary>
    public int Current { get; private set; }

    /// <summary>Labels of the groups of a CRO ("GNUM label"), or of the blocks.</summary>
    public IReadOnlyList<string> Names => _groups?.Select(g => $"{g.Number} {g.Label}".Trim()).ToList()
        ?? [.. Enumerable.Range(0, _blocks).Select(b => $"{b}")];

    // XPR, extended CPR
    byte[][] _banks;
    int _blockBanks, _blocks;

    // CRO
    sealed record Group(uint Number, string Label, uint Mask, int Base);
    List<Group> _groups;
    byte[] _flash;
    int _arm;                 // 0 idle, 1 &133C read, 2 &25C4 read (waiting for the command), 3 waiting for the GNUM
    int _reply;               // query: reads left of its answer
    byte _status = 2;

    /// <summary>A file that holds more than 512 KB, or that switches its content (XPR, CRO, extended CPR); null otherwise.</summary>
    public static CartridgeImage Read(byte[] data)
    {
        if (data == null || data.Length < 12 || !data.AsSpan(0, 4).SequenceEqual("RIFF"u8))
            return null;
        ReadOnlySpan<byte> form = data.AsSpan(8, 4);
        if (form.SequenceEqual("CXME"u8))
            return ReadXpr(data);
        if (form.SequenceEqual("CRO "u8))
            return ReadCro(data);
        return null;
    }

    /// <summary>A CPR of more than 32 banks (cb32 to cb95): blocks of 512 KB picked as those of an XPR.</summary>
    public static CartridgeImage FromExtendedCpr(byte[][] pages)
    {
        if (pages == null || pages.Length <= Pages)
            return null;
        CartridgeImage c = new() { Format = "CPR" };
        c.SetBanks(pages.Take(96).ToArray(), Pages);
        return c;
    }

    static uint U32(byte[] d, int p) => (uint)(d[p] | d[p + 1] << 8 | d[p + 2] << 16 | d[p + 3] << 24);

    /// <summary>The chunks of a RIFF part: (id, start of the data, length); a chunk past its container: an error.</summary>
    static IEnumerable<(string Id, int Start, int Length)> Chunks(byte[] d, int pos, int end)
    {
        while (pos + 8 <= end)
        {
            string id = Encoding.ASCII.GetString(d, pos, 4);
            uint length = U32(d, pos + 4);
            int start = pos + 8;
            if (length > end - start)
                throw new InvalidDataException(Lang.T("Cartridge.InvalidCartridge"));
            yield return (id, start, (int)length);
            pos = start + (int)length + (int)(length & 1);
        }
    }

    static CartridgeImage ReadXpr(byte[] d)
    {
        int end = (int)Math.Min(d.Length, 8L + U32(d, 4));
        List<byte[]> banks = [];
        int perBlock = 0;
        foreach ((string id, int start, int length) in Chunks(d, 12, end))
        {
            if (id == "NBBK" && length == 2)
            {
                int n = d[start] << 8 | d[start + 1];
                perBlock = n is >= 1 and <= Pages ? n : Pages;
            }
            else if (id[0] == 'C' && id[1] == 'X')
            {
                int bank = (byte)id[2] << 8 | (byte)id[3];
                if (bank >= 256)
                    continue;
                while (banks.Count <= bank)
                    banks.Add(null);
                byte[] page = new byte[Page];
                Array.Copy(d, start, page, 0, Math.Min(length, Page));
                banks[bank] = page;
            }
        }
        if (perBlock == 0 || banks.Count == 0)
            throw new InvalidDataException(Lang.T("Cartridge.EmptyCartridge"));
        CartridgeImage c = new() { Format = "XPR" };
        c.SetBanks([.. banks.Select(b => b ?? new byte[Page])], perBlock);
        return c;
    }

    void SetBanks(byte[][] banks, int perBlock)
    {
        _banks = banks;
        _blockBanks = perBlock;
        _blocks = Math.Max(1, (banks.Length + perBlock - 1) / perBlock);
        Current = -1;
        SelectBlock(0);
    }

    /// <summary>The 32 pages from the start of a block (those after the end of the file read 0).</summary>
    bool SelectBlock(int block)
    {
        if (block < 0 || block >= _blocks || block == Current)
            return false;
        Current = block;
        int first = block * _blockBanks;
        for (int i = 0; i < Pages; i++)
            Window[i] = first + i < _banks.Length ? _banks[first + i] : new byte[Page];
        return true;
    }

    static CartridgeImage ReadCro(byte[] d)
    {
        long riffEnd = 8L + U32(d, 4);
        if (riffEnd > d.Length || riffEnd < 12)
            throw new InvalidDataException(Lang.T("Cartridge.InvalidCartridge"));
        List<Group> groups = [];
        List<(int Base, int Page, byte[] Data)> placed = [];
        int baseAddress = 0;
        foreach ((string gid, int gstart, int glength) in Chunks(d, 12, (int)riffEnd))
        {
            if (gid != "GRRO")
                continue;
            uint number = (uint)groups.Count, mask = 0xFFFFFFFF;
            string label = "";
            int maxPage = -1, rank = 0;
            foreach ((string id, int start, int length) in Chunks(d, gstart, gstart + glength))
            {
                switch (id)
                {
                    case "GNUM" when length == 4:
                        number = U32(d, start);
                        break;
                    case "GMSK" when length == 4:
                        mask = U32(d, start);
                        break;
                    case "GLBL":
                        label = Encoding.Latin1.GetString(d, start, length).TrimEnd('\0');
                        break;
                    case "ROM ":
                        {
                            int page = rank++;
                            byte[] data = null;
                            foreach ((string rid, int rstart, int rlength) in Chunks(d, start, start + length))
                            {
                                if (rid == "RPHY" && rlength == 4)
                                    page = (int)Math.Min(U32(d, rstart), 1023);
                                else if (rid == "RDT ")
                                    data = d.AsSpan(rstart, rlength).ToArray();
                            }
                            if (data != null && data.Length > 0)
                            {
                                placed.Add((baseAddress, page, data));
                                maxPage = Math.Max(maxPage, page);
                            }
                            break;
                        }
                }
            }
            groups.Add(new Group(number, label, mask, baseAddress));
            if (maxPage >= 0)
                baseAddress += (maxPage + 1) * Page;
        }
        if (groups.Count == 0)
            throw new InvalidDataException(Lang.T("Cartridge.EmptyCartridge"));
        byte[] flash = new byte[Math.Max(Page, baseAddress)];
        foreach ((int b, int page, byte[] data) in placed)
            data.AsSpan(0, Math.Min(data.Length, flash.Length - b - page * Page)).CopyTo(flash.AsSpan(b + page * Page));
        CartridgeImage c = new() { Format = "CRO", _groups = groups, _flash = flash, _status = 0, Current = -1 };
        c.SelectGroup(0);
        return c;
    }

    /// <summary>The window of a group: each address of the 32 pages ANDed with its mask, plus its place.</summary>
    void SelectGroup(int index)
    {
        Group g = _groups[index];
        Current = index;
        bool whole = (g.Mask & (Pages * Page - 1)) == Pages * Page - 1;
        for (int p = 0; p < Pages; p++)
        {
            byte[] page = Window[p] ??= new byte[Page];
            if (whole)
            {
                // the usual mask (all the 19 address lines): the pages of the group one after the other
                long start = (long)g.Base + p * Page;
                int n = (int)Math.Clamp(_flash.Length - start, 0, Page);
                if (n > 0)
                    _flash.AsSpan((int)start, n).CopyTo(page);
                page.AsSpan(n).Clear();
                continue;
            }
            for (int o = 0; o < Page; o++)
            {
                long a = (long)(((uint)(p * Page + o)) & g.Mask) + g.Base;
                page[o] = a < _flash.Length ? _flash[a] : (byte)0;
            }
        }
    }

    /// <summary>Reset of the machine: the first block, the first group.</summary>
    public bool Reset()
    {
        _arm = 0;
        _reply = 0;
        if (_groups != null)
        {
            _status = 0;
            if (Current == 0)
                return false;
            SelectGroup(0);
            return true;
        }
        return SelectBlock(0);
    }

    /// <summary>
    /// A read of the cartridge (page of the window, offset in it), of the byte <paramref name="value"/>: the switches.
    /// Returns true when the window changed (to copy into the machine); <paramref name="value"/> may become the
    /// answer of a CRO query.
    /// </summary>
    public bool OnRead(int page, int offset, ref byte value)
    {
        if (_groups == null)
        {
            // XPR: a read of bank 0 at &3F00-&3FFF picks the block &FF - its low byte
            return page == 0 && (offset & 0x3F00) == 0x3F00 && SelectBlock(0xFF - (offset & 0xFF));
        }
        int address = page * Page + offset;
        bool changed = false;
        switch (_arm)
        {
            case 3:
                _arm = 0;
                changed = SelectByNumber((byte)address);
                return changed;
            case 2:
                _arm = 0;
                if (address == 0x10)
                    _arm = 3;
                else if (address == 0x11)
                    _reply = 2;
                return false;
            case 1:
                _arm = address == 0x25C4 ? 2 : address == 0x133C ? 1 : 0;
                return false;
        }
        if (address == 0x133C)
            _arm = 1;
        else if (_reply > 0)
        {
            _reply--;
            value = _reply == 1 ? (byte)_groups[Current].Number : _status;
        }
        return false;
    }

    bool SelectByNumber(byte number)
    {
        int i = _groups.FindIndex(g => g.Number == number);
        if (i < 0)
        {
            _status = 1;
            return false;
        }
        _status = 0;
        if (i == Current)
            return false;
        SelectGroup(i);
        return true;
    }

    /// <summary>Chooses a block or a group from the emulator (menu), as the program would.</summary>
    public bool Select(int index)
    {
        if (index < 0 || index >= Count)
            return false;
        if (_groups != null)
        {
            if (index == Current)
                return false;
            SelectGroup(index);
            return true;
        }
        return SelectBlock(index);
    }
}
