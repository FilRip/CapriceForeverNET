// CapriceForever.Core - IPF (SPS/CAPS) and RAW (KryoFlux "CT Raw") disk images, converted to Extended DSK.
// Port of Windows/IPF/TIPFContainer, TIPFTrack, TRAWContainer and TRAWTrack of Caprice Forever (version 2019,
// own decoder, without CAPSImg.dll). Copyright (C) Frédéric Coste - .NET port, GPL v3.
// The track bytes are kept in a managed array: the pointers of the original become indexes (-1 = NULL).
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace CapriceForever.Core.Disk;

// =====================================================================================================
// Containers
// =====================================================================================================
public static class FluxDiskImage
{
    static uint BE32(byte[] b, int p) => (uint)(b[p] << 24 | b[p + 1] << 16 | b[p + 2] << 8 | b[p + 3]);
    static string Id(byte[] b, int p) => p + 4 <= b.Length ? Encoding.ASCII.GetString(b, p, 4) : "";

    /// <summary>CRC32 of a record, its CRC field counted as 0.</summary>
    internal static unsafe uint RecordCrc(byte[] f, int p, int size)
    {
        byte[] copy = new byte[size];
        Array.Copy(f, p, copy, 0, size);
        copy[8] = copy[9] = copy[10] = copy[11] = 0;
        fixed (byte* c = copy)
            return Native.CRC32(c, (uint)size);
    }

    static unsafe uint Crc32(byte[] f, int p, int size)
    {
        if (size == 0)
            fixed (byte* c = new byte[1])
                return Native.CRC32(c, 0);
        fixed (byte* c = &f[p])
            return Native.CRC32(c, (uint)size);
    }

    public static bool IsIpf(byte[] f) => f.Length >= 12 && Id(f, 0) == "CAPS" && Id(f, 12) == "INFO";
    public static bool IsRaw(byte[] f) => f.Length >= 12 && Id(f, 0) == "CAPS" && !IsIpf(f);

    /// <summary>True if the IPF says it is an Amstrad CPC disk.</summary>
    public static bool IpfIsAmstrad(byte[] f)
    {
        if (!IsIpf(f) || f.Length < 12 + 96)
            return false;
        for (int i = 0; i < 4; i++)
            if (BE32(f, 12 + 12 + 48 + i * 4) == 4)
                return true;
        return false;
    }

    /// <summary>TIPFContainer::Load + BuildDSKStructure (own decoder, without CAPSImg.dll).</summary>
    public static byte[] IpfToDsk(byte[] f, bool checkPlatform = true)
    {
        if (Id(f, 0) != "CAPS" || BE32(f, 4) != 12)
            throw new InvalidDataException(Lang.T("FluxDiskImage.ThisNotIPFImage"));
        if (RecordCrc(f, 0, 12) != BE32(f, 8))
            throw new InvalidDataException(Lang.T("FluxDiskImage.IPFInvalidCAPSHeader"));
        int p = 12;
        if (Id(f, p) != "INFO" || BE32(f, p + 4) != 96 || RecordCrc(f, p, 96) != BE32(f, p + 8))
            throw new InvalidDataException(Lang.T("FluxDiskImage.IPFInvalidINFOBlock"));
        int info = p + 12;
        uint encoderType = BE32(f, info + 4);
        uint minTrack = BE32(f, info + 24), maxTrack = BE32(f, info + 28);
        uint minSide = BE32(f, info + 32), maxSide = BE32(f, info + 36);
        if (checkPlatform && !IpfIsAmstrad(f))
            throw new InvalidDataException(Lang.T("FluxDiskImage.ThisIPFImageNotAmstradCPCDisk"));
        p += 96;

        List<IpfTrack> tracks = [];
        while (p + 12 <= f.Length)
        {
            string id = Id(f, p);
            uint recordSize = BE32(f, p + 4);
            if (id == "IMGE")
            {
                if (recordSize != 80 || RecordCrc(f, p, 80) != BE32(f, p + 8))
                    throw new InvalidDataException(Lang.T("FluxDiskImage.IPFInvalidIMGEBlock"));
                int b = p + 12;
                tracks.Add(new IpfTrack
                {
                    TrackNumber = BE32(f, b),
                    SideNumber = BE32(f, b + 4),
                    StartByte = BE32(f, b + 20),
                    DataBits = BE32(f, b + 28),
                    GapBits = BE32(f, b + 32),
                    BlockCount = BE32(f, b + 40),
                    DataKey = BE32(f, b + 52),
                    EncoderType = encoderType,
                });
                p += 80;
            }
            else if (id == "DATA")
            {
                if (recordSize != 28 || RecordCrc(f, p, 28) != BE32(f, p + 8))
                    throw new InvalidDataException(Lang.T("FluxDiskImage.IPFInvalidDATABlock"));
                int b = p + 12;
                uint length = BE32(f, b), dataKey = BE32(f, b + 12);
                if (p + 28 + length > f.Length)
                    throw new InvalidDataException(Lang.T("FluxDiskImage.IPFDATABlockTruncated"));
                if (BE32(f, b + 8) != Crc32(f, p + 28, (int)length))
                    throw new InvalidDataException(Lang.T("FluxDiskImage.IPFWrongDataCRC"));
                IpfTrack track = tracks.Find(t => t.DataKey == dataKey) ?? throw new InvalidDataException(Lang.T("FluxDiskImage.IPFTrackNotFoundDATABlock"));
                int dsc = p + 28;
                for (uint i = 0; i < track.BlockCount; i++, dsc += 32)
                {
                    track.Descriptors.Add(new IpfTrack.IpfDescriptor
                    {
                        DataBits = BE32(f, dsc),
                        GapBits = BE32(f, dsc + 4),
                        DataBytes = BE32(f, dsc + 8),
                        GapBytes = BE32(f, dsc + 12),
                        EncoderType = BE32(f, dsc + 16),
                        Flags = BE32(f, dsc + 20),
                        GapDefault = BE32(f, dsc + 24),
                        DataOffset = BE32(f, dsc + 28),
                    });
                }
                track.ExtraData = new byte[length];
                Array.Copy(f, p + 28, track.ExtraData, 0, length);
                p += 28 + (int)length;
            }
            else
            {
                if (recordSize == 0)
                    break;
                p += (int)recordSize;
            }
        }
        foreach (IpfTrack t in tracks)
        {
            if (t.ExtraData == null)
                continue;
            t.BuildTrack();
            t.BuildSectors();
        }
        int nbTracks = (int)(maxTrack - minTrack + 1);
        int nbSides = (int)(maxSide - minSide + 1);
        return BuildDsk(tracks.ConvertAll(t => (FluxTrack)t), nbTracks, nbSides, weakData: true);
    }

    /// <summary>TRAWContainer::Load + BuildDSKStructure.</summary>
    public static byte[] RawToDsk(byte[] f)
    {
        if (Id(f, 0) != "CAPS" || BE32(f, 4) != 12 || RecordCrc(f, 0, 12) != BE32(f, 8))
            throw new InvalidDataException(Lang.T("FluxDiskImage.ThisNotRAWImageCTRaw"));
        int p = 12;
        List<RawTrack> tracks = [];
        RawTrack Get(uint id)
        {
            RawTrack t = tracks.Find(x => x.Id == id);
            if (t == null)
            {
                t = new RawTrack { Id = id };
                tracks.Add(t);
            }
            return t;
        }
        while (p + 12 <= f.Length)
        {
            string id = Id(f, p);
            uint recordSize = BE32(f, p + 4);
            if (id == "DATA")
            {
                if (recordSize != 28)
                    throw new InvalidDataException(Lang.T("FluxDiskImage.RAWInvalidDATABlock"));
                uint dataSize = BE32(f, p + 12);
                Get(BE32(f, p + 24)).DecodeFromStream(f, p, (int)Math.Min((long)dataSize + recordSize, f.Length - p));
                p += (int)(dataSize + recordSize);
            }
            else if (id == "TRCK")
            {
                if (recordSize != 28)
                    throw new InvalidDataException(Lang.T("FluxDiskImage.RAWInvalidTRCKBlock"));
                RawTrack t = Get(BE32(f, p + 24));
                t.HeadNumber = BE32(f, p + 12);
                t.TrackNumber = BE32(f, p + 16);
                p += 28;
            }
            else
            {
                // unknown record: skip it (the original looped forever)
                if (recordSize == 0)
                    break;
                p += (int)recordSize;
            }
        }
        foreach (RawTrack t in tracks)
            if (t.DetectTrack())
                t.BuildSectors();
        tracks.RemoveAll(t => t.TrackNumber == uint.MaxValue);
        int nbTracks = 0, nbSides = 0;
        foreach (RawTrack t in tracks)
        {
            nbTracks = Math.Max(nbTracks, (int)t.TrackNumber + 1);
            nbSides = Math.Max(nbSides, (int)t.HeadNumber + 1);
        }
        return BuildDsk(tracks.ConvertAll(t => (FluxTrack)t), nbTracks, nbSides, weakData: false);
    }

    /// <summary>BuildDSKStructure of the original: Extended DSK with the decoded sectors.</summary>
    static byte[] BuildDsk(List<FluxTrack> tracks, int nbTracks, int nbSides, bool weakData)
    {
        FluxTrack Find(int c, int s) => tracks.Find(t => t.Cylinder == c && t.Side == s);
        int sides = 0;
        for (int s = 0; s < nbSides; s++)
            if (tracks.Exists(t => t.Side == s && t.TrackSize > 0))
                sides++;
        if (sides == 0)
            throw new InvalidDataException(Lang.T("FluxDiskImage.NoReadableTrackImage"));
        nbTracks = Math.Min(nbTracks, 204 / sides);

        long total = Native.DSK_HEADER_SIZE;
        foreach (FluxTrack t in tracks)
            if (t.DSKSize > 0)
                total += t.DSKHeaderSize + t.DSKSize;
        byte[] dsk = new byte[total];
        Encoding.ASCII.GetBytes("EXTENDED CPC DSK File\r\nDisk-Info\r\n").CopyTo(dsk, 0);
        Encoding.ASCII.GetBytes("CaPriCe 4Ever").CopyTo(dsk, 0x22);
        dsk[0x30] = (byte)nbTracks;
        dsk[0x31] = (byte)sides;
        int n = 0;
        for (int c = 0; c < nbTracks; c++)
            for (int s = 0; s < sides; s++, n++)
            {
                FluxTrack t = Find(c, s);
                if (t != null && t.DSKSize > 0)
                    dsk[0x34 + n] = (byte)((t.DSKHeaderSize + t.DSKSize) >> 8);
            }

        int cur = Native.DSK_HEADER_SIZE;
        for (int c = 0; c < nbTracks; c++)
            for (int s = 0; s < sides; s++)
            {
                FluxTrack t = Find(c, s);
                if (t == null || t.DSKSize == 0)
                    continue;
                Encoding.ASCII.GetBytes("Track-Info\r\n").CopyTo(dsk, cur);
                dsk[cur + 0x10] = (byte)c;
                dsk[cur + 0x11] = (byte)s;
                dsk[cur + 0x14] = 2;
                dsk[cur + 0x15] = (byte)t.Sectors.Count;
                dsk[cur + 0x16] = t.GAP3Length;
                dsk[cur + 0x17] = 0xE5;
                int sectorData = cur + t.DSKHeaderSize;
                for (int i = 0; i < t.Sectors.Count; i++)
                {
                    FluxSector sec = t.Sectors[i];
                    int info = cur + 0x18 + i * 8;
                    Array.Copy(sec.CHRN, 0, dsk, info, 4);
                    dsk[info + 4] = sec.Flags[0];
                    dsk[info + 5] = sec.Flags[1];
                    uint size;
                    if (sec.WeakCount == 1)
                    {
                        size = sec.Size + (sec.Gap3 >= 0 ? sec.Gap3Length : 0);
                        if (sec.Data >= 0)
                            t.CopyData(dsk, sectorData, sec.Data, sec.Size);
                        sectorData += (int)sec.Size;
                    }
                    else
                    {
                        size = sec.DeclaredSize * sec.WeakCount + (sec.Gap3 >= 0 ? sec.Gap3Length : 0);
                        if (weakData)
                            FluxTrack.CopyFuzzyData(dsk, sectorData, sec);
                        sectorData += (int)(sec.DeclaredSize * sec.WeakCount);
                    }
                    dsk[info + 6] = (byte)size;
                    dsk[info + 7] = (byte)(size >> 8);
                    if (sec.Gap3 >= 0)
                    {
                        t.CopyData(dsk, sectorData, sec.Gap3, sec.Gap3Length);
                        sectorData += (int)sec.Gap3Length;
                    }
                }
                cur += t.DSKHeaderSize + t.DSKSize;
            }
        return dsk;
    }
}
