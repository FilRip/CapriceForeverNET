using System;
using System.Collections.Generic;
using System.Text;

namespace CapriceForever.Core.Host;

public unsafe partial class CpcMachine
{
    /// <summary>Contents of a .snr file, split: snapshot (as a .sna), disk names, start of the stream.</summary>
    public sealed class SnrFile
    {
        public byte[] Snapshot;
        public string DiskA, DiskB;
        public byte[] Data;
        public int StreamStart, KeysStart;

        public static SnrFile Read(byte[] f)
        {
            if (f.Length < 0x100 || Encoding.ASCII.GetString(f, 0, 8) != "RW - SNR")
                throw new System.IO.InvalidDataException(Lang.T("Snr.ThisFileNotCPCSessionSnr"));
            if (f[0x10] < 3)
                throw new System.IO.InvalidDataException(Lang.T("Snr.SnrSessionVersionNotSupported"));
            SnrFile r = new() { Data = f };
            int ramKB = (f[0x6B] + f[0x6C] * 256) & ~0x3F;
            int p = 0x100 + ramKB * 1024;
            List<byte> snapshot = new(f.AsSpan(0, Math.Min(p, f.Length)).ToArray());
            int version = 0;
            while (p + 4 <= f.Length)
            {
                string id = Encoding.ASCII.GetString(f, p, 4);
                if (id == "SNR ")
                {
                    r.KeysStart = p + 4;
                    r.StreamStart = p + 4 + 10 + (version == 0 ? 51 : 64) + 8;
                    break;
                }
                if (p + 8 > f.Length)
                    break;
                int size = (int)BitConverter.ToUInt32(f, p + 4);
                if (size < 0 || p + 8 + size > f.Length)
                    break;
                if (id == "DSCA")
                    r.DiskA = Encoding.UTF8.GetString(f, p + 8, size).TrimEnd('\0');
                else if (id == "DSCB")
                    r.DiskB = Encoding.UTF8.GetString(f, p + 8, size).TrimEnd('\0');
                else if (id == "SNRV")
                    version = size > 0 ? f[p + 8] : 0;
                else
                    snapshot.AddRange(f.AsSpan(p, 8 + size).ToArray());       // MEM, CPC+... : part of the snapshot
                p += 8 + size;
            }
            if (r.StreamStart == 0 || r.StreamStart > f.Length)
                throw new System.IO.InvalidDataException(Lang.T("Snr.SnrSessionWithoutGameData"));
            if (version > 1)
                throw new System.IO.InvalidDataException(Lang.F("Snr.SnrSessionVersionNotSupported2", version));
            byte[] sna = snapshot.ToArray();
            Encoding.ASCII.GetBytes("MV - SNA").CopyTo(sna, 0);
            r.Snapshot = sna;
            return r;
        }
    }
}
