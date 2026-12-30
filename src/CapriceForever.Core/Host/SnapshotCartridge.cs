// CapriceForever.Core - The cartridge of a CPC+ in a snapshot (.sna version 3), in two chunks:
//   - "CART" (that of ACE: other emulators read it): 1 byte the compression (0: none), 4 bytes the size of the
//     cartridge (high byte first: 16, 32, 64, 128, 256 or 512 KB), 2 bytes the number of cartridges (1), 2 bytes of
//     flags (0), then its bytes: the pages the Plus sees when the snapshot is taken;
//   - "CFCR" (Caprice Forever): 4 bytes the block or group seen (little endian), 1 byte of flags (bit 0: changed and
//     not saved), 2 bytes the length of the name of the cartridge (its path, UTF-8), the name, then the whole file of
//     the cartridge with its changes (.cpr, .xpr, .cro...): its other blocks and groups come back with it.
// Loading a snapshot reads the CFCR chunk, otherwise the CART one.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CapriceForever.Core.Host;

public static class SnapshotCartridge
{
    const int Page = 16384;

    /// <summary>The chunks of a cartridge to add to a snapshot.</summary>
    public static byte[] Chunks(CartridgeImage image, string path)
    {
        List<byte> chunks = [];
        // CART: the window (its size rounded up to the sizes ACE accepts)
        int pages = image.Window.Length;
        int size = Page;
        while (size < pages * Page && size < 32 * Page)
            size *= 2;
        byte[] cart = new byte[9 + size];
        BinaryPrimitives.WriteInt32BigEndian(cart.AsSpan(1), size);
        BinaryPrimitives.WriteInt16BigEndian(cart.AsSpan(5), 1);
        for (int p = 0; p < pages && (p + 1) * Page <= size; p++)
            image.Window[p].CopyTo(cart, 9 + p * Page);
        AddChunk(chunks, "CART", cart);
        // CFCR: the whole file
        byte[] name = Encoding.UTF8.GetBytes(path ?? "");
        byte[] file = image.FileBytes();
        byte[] cfcr = new byte[7 + name.Length + file.Length];
        BinaryPrimitives.WriteInt32LittleEndian(cfcr, image.Current);
        cfcr[4] = (byte)(image.Modified ? 1 : 0);
        BinaryPrimitives.WriteUInt16LittleEndian(cfcr.AsSpan(5), (ushort)name.Length);
        name.CopyTo(cfcr, 7);
        file.CopyTo(cfcr, 7 + name.Length);
        AddChunk(chunks, "CFCR", cfcr);
        return [.. chunks];
    }

    static void AddChunk(List<byte> list, string id, byte[] data)
    {
        list.AddRange(Encoding.ASCII.GetBytes(id));
        byte[] size = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(size, data.Length);
        list.AddRange(size);
        list.AddRange(data);
    }

    /// <summary>The chunks of a snapshot after its RAM: (id, start of the data, length).</summary>
    static IEnumerable<(string Id, int Start, int Length)> ChunksOf(byte[] sna)
    {
        if (sna == null || sna.Length < 0x100)
            yield break;
        int p = 0x100 + ((sna[0x6B] | sna[0x6C] << 8) & ~0x3F) * 1024;
        while (p + 8 <= sna.Length)
        {
            int size = BinaryPrimitives.ReadInt32LittleEndian(sna.AsSpan(p + 4));
            if (size < 0 || p + 8 + size > sna.Length)
                yield break;
            yield return (Encoding.Latin1.GetString(sna, p, 4), p + 8, size);
            p += 8 + size;
        }
    }

    /// <summary>
    /// The cartridge of a snapshot (null: none), its name (its path when it was taken; null with a CART chunk only),
    /// the block or group seen then, and whether it had changes not saved.
    /// </summary>
    public static CartridgeImage Read(byte[] sna, out string name, out int current, out bool modified)
    {
        name = null;
        current = 0;
        modified = false;
        (string Id, int Start, int Length)[] chunks = [.. ChunksOf(sna)];
        foreach ((string id, int start, int length) in chunks)
        {
            if (id != "CFCR" || length < 7)
                continue;
            current = BinaryPrimitives.ReadInt32LittleEndian(sna.AsSpan(start));
            modified = (sna[start + 4] & 1) != 0;
            int n = BinaryPrimitives.ReadUInt16LittleEndian(sna.AsSpan(start + 5));
            if (7 + n > length)
                continue;
            name = Encoding.UTF8.GetString(sna, start + 7, n);
            try
            {
                CartridgeImage image = CartridgeImage.Load(sna.AsSpan(start + 7 + n, length - 7 - n).ToArray());
                if (modified)
                    image.MarkModified();
                return image;
            }
            catch (Exception)
            {
                // a damaged file: the CART chunk, if any
            }
        }
        foreach ((string id, int start, int length) in chunks)
        {
            if (id != "CART" || length <= 9 || sna[start] != 0)
                continue;
            name = null;
            current = 0;
            return CartridgeImage.Load(sna.AsSpan(start + 9, length - 9).ToArray());
        }
        return null;
    }

    /// <summary>
    /// The machine of a snapshot gets its cartridge: its pages, and the system ROMs that came from the cartridge of the
    /// profile (lower ROM, BASIC page 1, AMSDOS page 3) taken from it.
    /// </summary>
    public static void Apply(CpcSettings s, CartridgeImage image, string path)
    {
        byte[][] old = s.CartridgePages ?? [];
        byte[][] pages = [.. image.Window];
        byte[] Copy(int n) => n < pages.Length ? (byte[])pages[n].Clone() : new byte[Page];
        bool Same(byte[] a, int n) => a != null && n < old.Length && a.AsSpan().SequenceEqual(old[n]);
        if (s.LowerROM == null || Same(s.LowerROM, 0))
            s.LowerROM = Copy(0);
        if (s.UpperROMs != null)
        {
            for (int i = 0; i < s.UpperROMs.Length; i++)
            {
                if (Same(s.UpperROMs[i], 1))
                    s.UpperROMs[i] = Copy(1);
                else if (Same(s.UpperROMs[i], 3))
                    s.UpperROMs[i] = Copy(3);
            }
        }
        s.CartridgePages = pages;
        s.CartridgeImage = image;
        s.CartridgePath = path;
    }

    /// <summary>The snapshot has a cartridge (CART or CFCR chunk).</summary>
    public static bool Has(byte[] sna) => ChunksOf(sna).Any(c => c.Id is "CART" or "CFCR");
}
