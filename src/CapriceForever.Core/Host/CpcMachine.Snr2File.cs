using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace CapriceForever.Core.Host;

public unsafe partial class CpcMachine
{
    // ------------------------------------------------------------------ reading
    /// <summary>Contents of a .snr2 file.</summary>
    public sealed class Snr2File
    {
        public CpcSettings Settings;
        internal readonly Dictionary<string, byte[]> Chunks = [];

        public static Snr2File Read(byte[] file)
        {
            if (file.Length < 8 || !file.AsSpan(0, 7).SequenceEqual(Snr2Magic))
                throw new InvalidDataException(Lang.T("Snr2.ThisFileNotSNR2SessionSnr2"));
            if (file[7] > Snr2Version)
                throw new InvalidDataException(Lang.T("Snr2.ThisSNR2SessionComesFromNewerVersion"));
            MemoryStream data = new();
            using (GZipStream gz = new(new MemoryStream(file, 8, file.Length - 8), CompressionMode.Decompress))
                gz.CopyTo(data);
            Snr2File f = new();
            byte[] all = data.ToArray();
            int p = 0;
            while (p + 8 <= all.Length)
            {
                string id = Encoding.ASCII.GetString(all, p, 4);
                int size = BitConverter.ToInt32(all, p + 4);
                if (size < 0 || p + 8 + size > all.Length)
                    throw new InvalidDataException(Lang.T("Snr2.DamagedSNR2Session"));
                f.Chunks[id] = all.AsSpan(p + 8, size).ToArray();
                p += 8 + size;
            }
            if (!f.Chunks.ContainsKey("MACH") || !f.Chunks.ContainsKey("SNAP") || !f.Chunks.ContainsKey("EVNT"))
                throw new InvalidDataException(Lang.T("Snr2.IncompleteSNR2Session"));
            f.Settings = JsonSerializer.Deserialize(f.Chunks["MACH"], CoreJsonContext.Default.CpcSettings);
            return f;
        }
    }
}
