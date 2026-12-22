// CapriceForever.Core - The palette files (.PAL) of The Advanced OCP Art Studio, saved with a screen or a window
// (RAYTRACE.SCR, RAYTRACE.PAL): a binary file of 239 bytes (load and execution address &8809):
//   0      screen mode (0, 1, 2)
//   1      colour animation: &FF on, &00 off
//   2      delay of the colour animation, in frames - 1
//   3      12 bytes for each of the pens 0 to 15, then 12 for the border: the colour of each of the 12 frames of the
//          animation, as written to the Gate Array (&40 + hardware colour)
//   207    16 bytes: the excluded inks
//   223    16 bytes: the protected inks
// On a disk it has an AMSDOS header; read with or without one.
using System.Linq;
using CapriceForever.Core.Disk;

namespace CapriceForever.Core.Imaging;

public static class PalFile
{
    public const int Length = 239;
    public const int Address = 0x8809;

    /// <summary>The colours of a .PAL file (with or without its AMSDOS header); null when it is not one.</summary>
    public static PalPalette Read(byte[] data)
    {
        if (data == null)
            return null;
        int start = data.Length >= 128 + 207 && AmsdosHeader.Read(data) != null ? 128 : 0;
        if (data.Length - start < 3 + 17 * 12 || data[start] > 3)
            return null;
        int[] pens = new int[16];
        for (int i = 0; i < 16; i++)
            pens[i] = data[start + 3 + i * 12] & 31;
        return new PalPalette(data[start], pens, data[start + 3 + 16 * 12] & 31);
    }

    /// <summary>
    /// A .PAL file of the colours (the same colour for the 12 frames, no animation, no excluded or protected ink),
    /// with its AMSDOS header (binary, &amp;8809, named <paramref name="name"/>) when <paramref name="header"/>.
    /// </summary>
    public static byte[] Write(PalPalette palette, string name = "PALETTE", bool header = true)
    {
        byte[] pal = new byte[Length];
        pal[0] = (byte)(palette.Mode & 3);
        for (int i = 0; i < 17; i++)
        {
            int hw = i < 16 ? palette.Pens[i] : palette.Border;
            for (int f = 0; f < 12; f++)
                pal[3 + i * 12 + f] = (byte)(0x40 | (hw & 31));
        }
        if (!header)
            return pal;
        byte[] file = new byte[128 + Length];
        string clean = new(name.ToUpperInvariant().Where(c => c is >= 'A' and <= 'Z' or >= '0' and <= '9' or '_' or '-').Take(8).ToArray());
        AmsdosHeader.CreateBinary(clean.Length > 0 ? clean : "PALETTE", "PAL", Length, Address, Address).CopyTo(file, 0);
        pal.CopyTo(file, 128);
        return file;
    }
}
