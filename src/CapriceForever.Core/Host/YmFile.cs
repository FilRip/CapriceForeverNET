// CapriceForever.Core - File YM5 (format of Arnaud Carré, "Leonard"): the registers of an AY / YM2149 at each frame.
// YM5 rather than YM6 (same layout, with the special effects of the Atari in more): read by all the players.
//
// Not packed (the players read it as it is, or packed with LHA -lh5-): "YM5!", "LeOnArD!", then in big endian the
// number of frames, the attributes (bit 0: interleaved data), the number of digidrums (0), the clock of the chip
// (1 MHz on the CPC), the frame rate (50 Hz), the frame of the loop, the size of the data that follows (0); then the
// name, the author and the comment (texts ended by 0), the registers, and "End!". The registers are interleaved:
// register 0 of all the frames, then register 1... 16 registers per frame (14 of the chip, 14 and 15 for the
// effects of the Atari, 0 here); register 13 at &FF: not written in this frame (the envelope is not restarted).
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace CapriceForever.Core.Host;

public static class YmFile
{
    /// <summary>Clock of the PSG of the CPC (Hz).</summary>
    public const int CpcClock = 1_000_000;

    /// <summary>The bytes of a YM5 file of these frames (16 registers each).</summary>
    public static byte[] Build(IReadOnlyList<byte[]> frames, string title, string author, string comment, int clock = CpcClock, int frameRate = 50)
    {
        using MemoryStream ms = new();
        void Ascii(string s) => ms.Write(Encoding.ASCII.GetBytes(s));
        void U32(uint v)
        {
            ms.WriteByte((byte)(v >> 24));
            ms.WriteByte((byte)(v >> 16));
            ms.WriteByte((byte)(v >> 8));
            ms.WriteByte((byte)v);
        }
        void U16(int v)
        {
            ms.WriteByte((byte)(v >> 8));
            ms.WriteByte((byte)v);
        }
        void Text(string s)
        {
            // Latin-1 at most (the players show ASCII): the other characters as '?'
            foreach (char c in s ?? "")
                ms.WriteByte(c < 256 ? (byte)c : (byte)'?');
            ms.WriteByte(0);
        }
        Ascii("YM5!");
        Ascii("LeOnArD!");
        U32((uint)frames.Count);
        U32(1);                     // interleaved
        U16(0);                     // digidrums
        U32((uint)clock);
        U16(frameRate);
        U32(0);                     // loop: at the start
        U16(0);                     // additional data
        Text(title);
        Text(author);
        Text(comment);
        for (int r = 0; r < 16; r++)
            foreach (byte[] f in frames)
                ms.WriteByte(f[r]);
        Ascii("End!");
        return ms.ToArray();
    }
}
