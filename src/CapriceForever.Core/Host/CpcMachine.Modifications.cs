// CapriceForever.Core - The list of the bytes modified (Outils > Modifications): in the memory, the RAM changed by the
// user and the ROMs changed (CpcMachine.UserEdits.cs); on the media, the disks (compared with the disk as inserted or
// saved, CpcMachine.DiskOriginal.cs) and the cartridge (compared with its file). The bytes that follow each other in
// one place make one run.
using System;
using System.Collections.Generic;
using System.Linq;

namespace CapriceForever.Core.Host;

public sealed unsafe partial class CpcMachine
{
    /// <summary>The runs of bytes modified in the memory (RAM, ROMs), by place then address.</summary>
    public List<ModificationRun> MemoryModifications()
    {
        List<ModificationRun> runs = [];
        // the RAM: the first 64 KB (block 0), then the extensions (block n: from n × 64 KB)
        List<(long Offset, byte Before)> ram = [.. _ramEdits.Where(e => IsRamEdited(e.Key)).Select(e => (e.Key, e.Value)).OrderBy(e => e.Key)];
        AddRuns(runs, ram.Select(e => (e.Offset, e.Before, NativeCPC->pbRAM[e.Offset])),
            o => (int)(o / 0x10000),
            (block, first, last, before, after) => new ModificationRun
            {
                Kind = ModificationKind.Ram, Block = block, Start = (int)(first % 0x10000), End = (int)(last % 0x10000), Before = before, After = after,
            });
        // the ROMs: each one at its place (&0000 the lower ROM, &C000 the upper ROMs)
        foreach ((int block, (IntPtr r, byte[] before)) in _romEdits.OrderBy(e => e.Key == LowerRomBlock ? int.MinValue : -e.Key))
        {
            byte* rom = (byte*)r;
            if (RomOfBlock(NativeCPC, block) != rom)
                continue;
            int start = RomBlockStart(block);
            List<(long, byte, byte)> bytes = [];
            for (int i = 0; i < Native.ROM_SIZE; i++)
                if (rom[i] != before[i])
                    bytes.Add((i, before[i], rom[i]));
            AddRuns(runs, bytes, _ => block,
                (b, first, last, bf, af) => new ModificationRun
                {
                    Kind = ModificationKind.Rom, Block = b, Start = start + (int)first, End = start + (int)last, Before = bf, After = af,
                });
        }
        return runs;
    }

    /// <summary>The runs of bytes modified on the media: the disks (by drive, track, side, sector), the cartridge (by bank).</summary>
    public List<ModificationRun> MediaModifications()
    {
        List<ModificationRun> runs = [];
        foreach (DiskDrive d in new[] { DiskDrive.A, DiskDrive.B })
            AddDiskRuns(runs, d);
        if (_cartridgeImage?.Modified == true)
        {
            byte[][] banks = _cartridgeImage.Banks;
            for (int b = 0; b < banks.Length; b++)
            {
                List<(long, byte, byte)> bytes = [];
                for (int i = 0; i < Native.ROM_SIZE; i++)
                    if (_cartridgeImage.IsByteModified(b, i))
                        bytes.Add((i, _cartridgeImage.SavedByte(b, i), banks[b][i]));
                int bank = b;
                AddRuns(runs, bytes, _ => bank,
                    (_, first, last, bf, af) => new ModificationRun
                    {
                        Kind = ModificationKind.Cartridge, Bank = bank, Start = (int)first, End = (int)last, Before = bf, After = af,
                    });
            }
        }
        return runs;
    }

    void AddDiskRuns(List<ModificationRun> runs, DiskDrive d)
    {
        tDrive* drive = GetDrive(d);
        DiskOriginal o = _diskOriginal[(int)d];
        if (drive->dataP == null || o == null || drive->altered == 0)
            return;
        int sides = drive->sides != 0 ? 2 : 1;
        for (int t = 0; t < drive->tracks && t < Native.DSK_TRACKMAX; t++)
        {
            for (int s = 0; s < sides; s++)
            {
                tTrack* track = GetTrack(drive, t, s);
                o.Track.TryGetValue(t * 2 + s, out (byte[] Chrn, byte[] Data)[] old);
                for (int i = 0; i < track->sectors && i < Native.DSK_SECTORMAX; i++)
                {
                    tSector* sector = &track->sector_0 + i;
                    int size = sector->data == null ? 0 : (int)sector->data_size;
                    bool same = old != null && i < old.Length && old[i].Data.Length == size
                                && sector->CHRN[0] == old[i].Chrn[0] && sector->CHRN[1] == old[i].Chrn[1]
                                && sector->CHRN[2] == old[i].Chrn[2] && sector->CHRN[3] == old[i].Chrn[3];
                    int track0 = t, side0 = s, index0 = i;
                    byte id = sector->CHRN[2];
                    if (!same)
                    {
                        // a sector that was not there (another ID, another size): the whole sector
                        if (size > 0)
                            runs.Add(new ModificationRun
                            {
                                Kind = ModificationKind.Disk, Drive = d, Track = t, Side = s, SectorIndex = i, SectorId = id,
                                Start = 0, End = Math.Max(0, size - 1), NewSector = true,
                            });
                        continue;
                    }
                    byte[] before = old[i].Data;
                    List<(long, byte, byte)> bytes = [];
                    for (int k = 0; k < size; k++)
                        if (sector->data[k] != before[k])
                            bytes.Add((k, before[k], sector->data[k]));
                    AddRuns(runs, bytes, _ => 0,
                        (_, first, last, bf, af) => new ModificationRun
                        {
                            Kind = ModificationKind.Disk, Drive = d, Track = track0, Side = side0, SectorIndex = index0, SectorId = id,
                            Start = (int)first, End = (int)last, Before = bf, After = af,
                        });
                }
            }
        }
    }

    /// <summary>
    /// Annuler (Outils > Modifications): the bytes of a run get their values of before again (the RAM and the ROMs:
    /// their values before the user changed them; a disk: those of the disk as inserted or saved; the cartridge: those
    /// of its file). False when it cannot be done: a sector that was not on the disk (formatted again).
    /// </summary>
    public bool RevertModification(ModificationRun r)
    {
        switch (r.Kind)
        {
            case ModificationKind.Ram:
                for (int a = r.Start; a <= r.End; a++)
                {
                    long offset = (long)r.Block * 0x10000 + a;
                    if (_ramEdits.TryGetValue(offset, out byte before))
                    {
                        NativeCPC->pbRAM[offset] = before;
                        _ramEdits.Remove(offset);
                    }
                }
                return true;
            case ModificationKind.Rom:
                {
                    if (!_romEdits.TryGetValue(r.Block, out (IntPtr Rom, byte[] Before) e) || RomOfBlock(NativeCPC, r.Block) != (byte*)e.Rom)
                        return false;
                    byte* rom = (byte*)e.Rom;
                    int start = RomBlockStart(r.Block);
                    for (int a = r.Start; a <= r.End; a++)
                        rom[(a - start) & 0x3FFF] = e.Before[(a - start) & 0x3FFF];
                    return true;
                }
            case ModificationKind.Disk:
                {
                    if (r.NewSector)
                        return false;
                    byte[] original = ReadDiskSectorOriginal(r.Drive, r.Track, r.Side, r.SectorIndex);
                    byte[] now = ReadDiskSector(r.Drive, r.Track, r.Side, r.SectorIndex);
                    if (original == null || now == null || original.Length != now.Length || r.End >= now.Length)
                        return false;
                    Array.Copy(original, r.Start, now, r.Start, r.Length);
                    return WriteDiskSector(r.Drive, r.Track, r.Side, r.SectorIndex, now);
                }
            case ModificationKind.Cartridge:
                if (_cartridgeImage == null)
                    return false;
                for (int o = r.Start; o <= r.End; o++)
                    PokeCartridge(r.Bank, o, _cartridgeImage.SavedByte(r.Bank, o));
                return true;
        }
        return false;
    }

    /// <summary>
    /// Cuts the bytes (sorted by place) into runs: a byte that follows the one before in the same area (key) goes on
    /// the run; one byte alone keeps its value before and after.
    /// </summary>
    static void AddRuns(List<ModificationRun> runs, IEnumerable<(long Place, byte Before, byte After)> bytes, Func<long, int> area,
        Func<int, long, long, int, int, ModificationRun> make)
    {
        long first = -1, last = -1;
        int key = 0;
        byte before = 0, after = 0;
        void Flush()
        {
            if (first < 0)
                return;
            bool one = first == last;
            runs.Add(make(key, first, last, one ? before : -1, one ? after : -1));
        }
        foreach ((long place, byte b, byte a) in bytes)
        {
            int k = area(place);
            if (first >= 0 && place == last + 1 && k == key)
            {
                last = place;
                continue;
            }
            Flush();
            first = last = place;
            key = k;
            before = b;
            after = a;
        }
        Flush();
    }
}
