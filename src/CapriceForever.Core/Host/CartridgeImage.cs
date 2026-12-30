// CapriceForever.Core - A CPC+ / GX4000 cartridge as its file holds it: its 16 KB banks, the pages the Plus sees
// (Window, its cartridge port has 19 address lines: 32 pages of 16 KB at most), the changes made to it (Poke) and
// the file written again with them (Save: the bytes of the banks put back at their place in the file, the rest of
// the file kept as it was).
//   - CPR (RIFF "AMS!", chunks cb00 to cb31) or a raw binary cut into 16 KB pages: the pages are the banks;
//   - extended CPR (chunks cb32 to cb95, up to 1.5 MB): blocks of 32 banks picked as those of an XPR;
//   - XPR (RIFF form "CXME", as RASM writes it: BUILDCPR EXTENDED): an NBBK chunk (2 bytes, high byte first: the
//     banks of one block, 1 to 32) and one chunk a 16 KB bank named 'C','X', bank high, bank low (up to 256 banks,
//     4 MB). The program picks the block with a read of bank 0 at &3FFF - block: this read gives the byte of the old
//     block, the next ones those of the new block; a block past the end changes nothing; a block of less than 32
//     banks is followed by the banks after it in the file;
//   - CRO ("Containers ROms", RIFF form "CRO ", Logon-System): groups (GRRO: GNUM number, GLBL label, GMSK address
//     mask, ROM chunks of RPHY page, RDT data...). The banks are those of its flash: the pages of the groups one
//     after the other (holes reading 0). A group is a window of 32 pages: the cartridge address ANDed with GMSK, plus
//     the place of the group. The first group of the file is the one at the start; the program changes it with reads
//     only, from RAM: &133C then &25C4 (no other read of the cartridge between them), then &0010 (select: the low
//     byte of the address of the next read is the GNUM) or &0011 (query: the next two reads give the GNUM, then the
//     status 0 OK, 1 unknown group, 2 no CRO). These are the commands proposed for the PicoGX in the integration
//     guide of the CRO format.
// The window is copied into the pages of the machine when the block or group changes (CpcMachine.CartridgeBus.cs).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace CapriceForever.Core.Host;

public sealed class CartridgeImage
{
    /// <summary>The pages the Plus can see (its 19 address lines).</summary>
    public const int Pages = 32;
    const int Page = 16384;

    /// <summary>"CPR", "XPR", "CRO" or "BIN" (a raw binary).</summary>
    public string Format { get; private init; }

    /// <summary>The pages the Plus sees now (32 for a cartridge that switches its content, its pages otherwise).</summary>
    public byte[][] Window { get; private set; }

    /// <summary>The 16 KB banks of the file (a CRO: the pages of its flash, groups one after the other).</summary>
    public byte[][] Banks => _banks;

    /// <summary>The program of the cartridge changes the pages the Plus sees (XPR of several blocks, extended CPR, CRO).</summary>
    public bool Switches => _groups != null || _blocks > 1;

    /// <summary>Number of blocks (XPR, extended CPR) or of groups (CRO); 1 for an ordinary cartridge.</summary>
    public int Count => _groups?.Count ?? _blocks;

    /// <summary>The block or the group the Plus sees now (its index, 0 for the first).</summary>
    public int Current { get; private set; }

    /// <summary>Banks of a block (XPR: NBBK; extended CPR: 32; 0 for an ordinary cartridge or a CRO).</summary>
    public int BlockBanks => _blocks > 1 || Format == "XPR" ? _blockBanks : 0;

    /// <summary>Labels of the groups of a CRO ("GNUM label"), or the numbers of the blocks.</summary>
    public IReadOnlyList<string> Names => _groups?.Select(g => $"{g.Number} {g.Label}".Trim()).ToList()
        ?? [.. Enumerable.Range(0, _blocks).Select(b => $"{b}")];

    /// <summary>A byte of a bank differs from the file (as read or written); a byte put back to its value is no longer a change.</summary>
    public bool Modified => _differences > 0 || _forcedModified;

    /// <summary>The banks as the file holds them (read or written): what a byte is compared with.</summary>
    byte[][] _saved;
    int _differences;                                 // bytes of the banks that differ from _saved
    bool _forcedModified;                             // changes whose origin is unknown (a snapshot of a cartridge not found)

    byte[][] _banks;
    byte[] _source;
    readonly List<Segment> _segments = [];
    byte[][] _blank;                                  // the pages of the window past the end of the file (read 0)

    /// <summary>Bytes of a bank at a place of the file.</summary>
    readonly record struct Segment(int FileOffset, int Bank, int BankOffset, int Length);

    // XPR, extended CPR
    int _blockBanks, _blocks = 1;

    // CRO
    sealed record Group(uint Number, string Label, uint Mask, int BasePage, int PageCount);
    List<Group> _groups;
    int _arm;                 // 0 idle, 1 &133C read, 2 &25C4 read (waiting for the command), 3 waiting for the GNUM
    int _reply;               // query: reads left of its answer
    byte _status = 2;

    /// <summary>Reads a cartridge file: .cpr, .xpr, .cro, or a raw binary.</summary>
    public static CartridgeImage Load(byte[] data)
    {
        if (data == null || data.Length < 12)
            throw new InvalidDataException(Lang.T("Cartridge.InvalidCartridge"));
        CartridgeImage c;
        if (data.AsSpan(0, 4).SequenceEqual("RIFF"u8))
        {
            ReadOnlySpan<byte> form = data.AsSpan(8, 4);
            c = form.SequenceEqual("CXME"u8) ? ReadXpr(data)
                : form.SequenceEqual("CRO "u8) ? ReadCro(data)
                : form.SequenceEqual("AMS!"u8) ? ReadCpr(data)
                : ReadRaw(data);
        }
        else
            c = ReadRaw(data);
        c._source = data;
        c.KeepSaved();
        return c;
    }

    /// <summary>The banks of now become those of the file (read, written): no byte differs.</summary>
    void KeepSaved()
    {
        _saved = [.. _banks.Select(b => (byte[])b.Clone())];
        _differences = 0;
        _forcedModified = false;
    }

    /// <summary>The value of a byte in the file (as read or written).</summary>
    public byte SavedByte(int bank, int offset) => _saved[bank][offset];

    /// <summary>The byte differs from the file (a change not saved).</summary>
    public bool IsByteModified(int bank, int offset) =>
        bank >= 0 && bank < _banks.Length && offset >= 0 && offset < Page && _banks[bank][offset] != _saved[bank][offset];

    /// <summary>
    /// The banks of the file the cartridge came from (a snapshot of a cartridge changed): what its bytes are compared
    /// with. Ignored when that file does not have the same banks.
    /// </summary>
    public void CompareWith(byte[] originalFile)
    {
        CartridgeImage o;
        try
        {
            o = Load(originalFile);
        }
        catch (Exception)
        {
            return;
        }
        if (o._banks.Length != _banks.Length)
            return;
        _saved = o._banks;
        _differences = 0;
        for (int b = 0; b < _banks.Length; b++)
            for (int i = 0; i < Page; i++)
                if (_banks[b][i] != _saved[b][i])
                    _differences++;
        _forcedModified = false;
    }

    static uint U32(byte[] d, int p) => (uint)(d[p] | d[p + 1] << 8 | d[p + 2] << 16 | d[p + 3] << 24);

    /// <summary>The chunks of a RIFF part: (id, start of the data, length); a chunk past its container: an error.</summary>
    static IEnumerable<(string Id, int Start, int Length)> Chunks(byte[] d, int pos, int end)
    {
        while (pos + 8 <= end)
        {
            string id = Encoding.Latin1.GetString(d, pos, 4);
            uint length = U32(d, pos + 4);
            int start = pos + 8;
            if (length > end - start)
                throw new InvalidDataException(Lang.T("Cartridge.InvalidCartridge"));
            yield return (id, start, (int)length);
            pos = start + (int)length + (int)(length & 1);
        }
    }

    /// <summary>A bank read from a chunk (its first 16 KB), noted to be written back there.</summary>
    void AddBank(List<byte[]> banks, int index, byte[] d, int start, int length)
    {
        while (banks.Count <= index)
            banks.Add(null);
        byte[] page = new byte[Page];
        int n = Math.Min(length, Page);
        Array.Copy(d, start, page, 0, n);
        banks[index] = page;
        if (n > 0)
            _segments.Add(new Segment(start, index, 0, n));
    }

    static CartridgeImage ReadRaw(byte[] d)
    {
        CartridgeImage c = new() { Format = "BIN" };
        List<byte[]> banks = [];
        for (int offset = 0; offset < d.Length; offset += Page)
            c.AddBank(banks, banks.Count, d, offset, Math.Min(Page, d.Length - offset));
        c.SetPlain(banks);
        return c;
    }

    /// <summary>TEmulator::LoadCartridge: chunks cbNN (NN decimal, 00 to 99); more than 32 banks: an extended CPR.</summary>
    static CartridgeImage ReadCpr(byte[] d)
    {
        CartridgeImage c = new() { Format = "CPR" };
        List<byte[]> banks = [];
        int end = (int)Math.Min(d.Length, U32(d, 4));
        int pos = 12;
        // the original reads the chunks one after the other without padding (size as given)
        while (pos + 8 <= end)
        {
            long size = U32(d, pos + 4);
            int start = pos + 8;
            if (d[pos] == 'c' && d[pos + 1] == 'b' && char.IsAsciiDigit((char)d[pos + 2]) && char.IsAsciiDigit((char)d[pos + 3]))
            {
                int index = (d[pos + 2] - '0') * 10 + (d[pos + 3] - '0');
                c.AddBank(banks, index, d, start, (int)Math.Max(0, Math.Min(size, d.Length - start)));
            }
            pos = (int)Math.Min(int.MaxValue, start + size);
        }
        if (banks.Count == 0)
            throw new InvalidDataException(Lang.T("Cartridge.EmptyCartridge"));
        if (banks.Count > Pages)
            c.SetBanks([.. banks.Select(b => b ?? new byte[Page])], Pages);
        else
            c.SetPlain(banks);
        return c;
    }

    void SetPlain(List<byte[]> banks)
    {
        if (banks.Count == 0)
            throw new InvalidDataException(Lang.T("Cartridge.EmptyCartridge"));
        _banks = [.. banks.Select(b => b ?? new byte[Page])];
        Window = [.. _banks];
    }

    static CartridgeImage ReadXpr(byte[] d)
    {
        CartridgeImage c = new() { Format = "XPR" };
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
                if (bank < 256)
                    c.AddBank(banks, bank, d, start, length);
            }
        }
        if (perBlock == 0 || banks.Count == 0)
            throw new InvalidDataException(Lang.T("Cartridge.EmptyCartridge"));
        c.SetBanks([.. banks.Select(b => b ?? new byte[Page])], perBlock);
        return c;
    }

    void SetBanks(byte[][] banks, int perBlock)
    {
        _banks = banks;
        _blockBanks = perBlock;
        _blocks = Math.Max(1, (banks.Length + perBlock - 1) / perBlock);
        Window = new byte[Pages][];
        _blank = new byte[Pages][];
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
            Window[i] = first + i < _banks.Length ? _banks[first + i] : _blank[i] ??= new byte[Page];
        return true;
    }

    static CartridgeImage ReadCro(byte[] d)
    {
        long riffEnd = 8L + U32(d, 4);
        if (riffEnd > d.Length || riffEnd < 12)
            throw new InvalidDataException(Lang.T("Cartridge.InvalidCartridge"));
        List<Group> groups = [];
        List<(int Address, int FileOffset, int Length)> placed = [];
        int basePage = 0;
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
                            int dataStart = -1, dataLength = 0;
                            foreach ((string rid, int rstart, int rlength) in Chunks(d, start, start + length))
                            {
                                if (rid == "RPHY" && rlength == 4)
                                    page = (int)Math.Min(U32(d, rstart), 1023);
                                else if (rid == "RDT ")
                                    (dataStart, dataLength) = (rstart, rlength);
                            }
                            if (dataStart >= 0 && dataLength > 0)
                            {
                                placed.Add(((basePage + page) * Page, dataStart, dataLength));
                                maxPage = Math.Max(maxPage, page);
                            }
                            break;
                        }
                }
            }
            groups.Add(new Group(number, label, mask, basePage, maxPage + 1));
            basePage += maxPage + 1;
        }
        if (groups.Count == 0)
            throw new InvalidDataException(Lang.T("Cartridge.EmptyCartridge"));
        CartridgeImage c = new() { Format = "CRO", _groups = groups, _status = 0, Current = -1 };
        c._banks = new byte[Math.Max(1, basePage)][];
        for (int i = 0; i < c._banks.Length; i++)
            c._banks[i] = new byte[Page];
        foreach ((int address, int fileOffset, int length) in placed)
        {
            // the data of a ROM, cut at the edges of the banks (a ROM of more than 16 KB goes on in the next ones)
            for (int done = 0; done < length;)
            {
                int a = address + done;
                int bank = a / Page, offset = a % Page;
                if (bank >= c._banks.Length)
                    break;
                int n = Math.Min(length - done, Page - offset);
                Array.Copy(d, fileOffset + done, c._banks[bank], offset, n);
                c._segments.Add(new Segment(fileOffset + done, bank, offset, n));
                done += n;
            }
        }
        c.Window = new byte[Pages][];
        c.SelectGroup(0);
        return c;
    }

    /// <summary>The usual mask (all the 19 address lines): the pages of the group one after the other.</summary>
    static bool WholeMask(Group g) => (g.Mask & (Pages * Page - 1)) == Pages * Page - 1;

    /// <summary>The window of a group: each address of the 32 pages ANDed with its mask, plus its place.</summary>
    void SelectGroup(int index)
    {
        Group g = _groups[index];
        Current = index;
        bool whole = WholeMask(g);
        for (int p = 0; p < Pages; p++)
        {
            byte[] page = Window[p] ??= new byte[Page];
            if (whole)
            {
                int bank = g.BasePage + p;
                if (bank < _banks.Length)
                    _banks[bank].CopyTo(page, 0);
                else
                    page.AsSpan().Clear();
                continue;
            }
            for (int o = 0; o < Page; o++)
            {
                long a = (long)(((uint)(p * Page + o)) & g.Mask) + (long)g.BasePage * Page;
                page[o] = a < (long)_banks.Length * Page ? _banks[a / Page][a % Page] : (byte)0;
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
        return _blockBanks > 0 && SelectBlock(0);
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
        switch (_arm)
        {
            case 3:
                _arm = 0;
                return SelectByNumber((byte)address);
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

    /// <summary>Chooses a block or a group from the emulator (snapshot), as the program would.</summary>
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
        return _blockBanks > 0 && SelectBlock(index);
    }

    // ------------------------------------------------------------------ banks
    /// <summary>The block or group a bank belongs to and its page there (block -1: an ordinary cartridge).</summary>
    public (int Block, int Page) BankPlace(int bank)
    {
        if (_groups != null)
        {
            for (int i = 0; i < _groups.Count; i++)
                if (bank >= _groups[i].BasePage && bank < _groups[i].BasePage + _groups[i].PageCount)
                    return (i, bank - _groups[i].BasePage);
            return (-1, bank);
        }
        return _blockBanks > 0 ? (bank / _blockBanks, bank % _blockBanks) : (-1, bank);
    }

    /// <summary>The page of the window where the Plus sees a bank now; -1 if it does not see it, -2 if it sees it somewhere (CRO of another mask).</summary>
    public int WindowPageOfBank(int bank)
    {
        if (bank < 0 || bank >= _banks.Length)
            return -1;
        if (_groups != null)
        {
            Group g = _groups[Current];
            if (!WholeMask(g))
                return -2;
            int p = bank - g.BasePage;
            return p is >= 0 and < Pages ? p : -1;
        }
        if (_blockBanks > 0)
        {
            int p = bank - Current * _blockBanks;
            return p is >= 0 and < Pages ? p : -1;
        }
        return bank;
    }

    /// <summary>The bank the Plus sees at a page of the window; -1 when none (past the end, CRO of another mask).</summary>
    public int BankOfWindowPage(int page)
    {
        if (page < 0 || page >= Window.Length)
            return -1;
        if (_groups != null)
        {
            Group g = _groups[Current];
            int b = g.BasePage + page;
            return WholeMask(g) && b < _banks.Length ? b : -1;
        }
        if (_blockBanks > 0)
        {
            int b = Current * _blockBanks + page;
            return b < _banks.Length ? b : -1;
        }
        return page;
    }

    /// <summary>The bytes of the bank kept in the file (the others, a bank missing in an XPR, cannot be saved).</summary>
    public int SavedBytes(int bank) => _segments.Where(s => s.Bank == bank).Sum(s => s.Length);

    /// <summary>
    /// Changes a byte of a bank. Returns the page of the window that shows it (to copy into the machine), -1 if the
    /// Plus does not see it now, -2 if the whole window changed.
    /// </summary>
    public int Poke(int bank, int offset, byte value)
    {
        if (bank < 0 || bank >= _banks.Length || offset < 0 || offset >= Page)
            return -1;
        bool was = _banks[bank][offset] != _saved[bank][offset];
        _banks[bank][offset] = value;
        bool now = value != _saved[bank][offset];
        _differences += (now ? 1 : 0) - (was ? 1 : 0);
        int page = WindowPageOfBank(bank);
        if (_groups != null)
        {
            // the window of a CRO is a copy of its banks
            if (page >= 0)
                Window[page][offset] = value;
            else if (page == -2)
                SelectGroup(Current);
        }
        return page;
    }

    /// <summary>The file with the changes (the bytes of the banks at their places, the rest as read); no longer modified.</summary>
    public byte[] Save()
    {
        byte[] file = (byte[])_source.Clone();
        foreach (Segment s in _segments)
            Array.Copy(_banks[s.Bank], s.BankOffset, file, s.FileOffset, s.Length);
        _source = file;
        KeepSaved();
        return (byte[])file.Clone();
    }

    /// <summary>The file with the changes, without writing it (snapshots).</summary>
    public byte[] FileBytes()
    {
        byte[] file = (byte[])_source.Clone();
        foreach (Segment s in _segments)
            Array.Copy(_banks[s.Bank], s.BankOffset, file, s.FileOffset, s.Length);
        return file;
    }

    /// <summary>The changes are kept (a snapshot brings back a modified cartridge): written when the user saves it.</summary>
    public void MarkModified() => _forcedModified = true;
}
