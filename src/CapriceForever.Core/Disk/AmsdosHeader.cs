using System.Text;

namespace CapriceForever.Core.Disk;

/// <summary>AMSDOS header of a file (first 128 bytes), when its checksum is right.</summary>
public sealed record AmsdosHeader(string Name, byte Type, int Load, int Length, int Entry)
{
    public string TypeName => (Type & 0x0E) switch
    {
        0 => "BASIC",
        2 => Lang.T("CdtViewer.Binary"),
        4 => Lang.T("AmsdosFileSystem.Screen"),
        6 => "ASCII",
        _ => Lang.F("CdtViewer.Type2", Type),
    } + ((Type & 1) != 0 ? Lang.T("AmsdosFileSystem.Protected") : "");

    /// <summary>The header of <paramref name="data"/>, or null (no header: checksum wrong).</summary>
    public static AmsdosHeader Read(byte[] data)
    {
        if (data == null || data.Length < 128)
            return null;
        int sum = 0;
        for (int i = 0; i < 67; i++)
            sum += data[i];
        if ((sum & 0xFFFF) != (data[67] | data[68] << 8))
            return null;
        if (sum == 0)
            return null;                       // 128 zeros: not a header
        string name = Encoding.ASCII.GetString(data, 1, 8).TrimEnd() + "." + Encoding.ASCII.GetString(data, 9, 3).TrimEnd();
        int length = data[64] | data[65] << 8 | data[66] << 16;
        return new AmsdosHeader(name.TrimEnd('.'), data[18], data[21] | data[22] << 8, length, data[26] | data[27] << 8);
    }

    /// <summary>A binary header (type 2) for <paramref name="length"/> bytes.</summary>
    public static byte[] CreateBinary(string name, string ext, int length, int load, int entry, int user = 0) =>
        Create(name, ext, 2, length, load, entry, user);

    /// <summary>A header of any type (that of a tape header: 0 BASIC, 1 protected, 2 binary...) for <paramref name="length"/> bytes.</summary>
    public static byte[] Create(string name, string ext, byte type, int length, int load, int entry, int user = 0)
    {
        byte[] h = new byte[128];
        h[0] = (byte)user;
        Encoding.ASCII.GetBytes(name.PadRight(8)[..8]).CopyTo(h, 1);
        Encoding.ASCII.GetBytes(ext.PadRight(3)[..3]).CopyTo(h, 9);
        h[18] = type;
        h[21] = (byte)load;
        h[22] = (byte)(load >> 8);
        h[23] = 0xFF;                                    // first block
        h[24] = (byte)length;
        h[25] = (byte)(length >> 8);
        h[26] = (byte)entry;
        h[27] = (byte)(entry >> 8);
        h[64] = (byte)length;
        h[65] = (byte)(length >> 8);
        h[66] = (byte)(length >> 16);
        SetChecksum(h);
        return h;
    }

    /// <summary>Puts another name into a header (then its checksum again).</summary>
    public static void Rename(byte[] data, string name, string ext, int user)
    {
        data[0] = (byte)user;
        Encoding.ASCII.GetBytes(name.PadRight(8)[..8]).CopyTo(data, 1);
        Encoding.ASCII.GetBytes(ext.PadRight(3)[..3]).CopyTo(data, 9);
        SetChecksum(data);
    }

    static void SetChecksum(byte[] h)
    {
        int sum = 0;
        for (int i = 0; i < 67; i++)
            sum += h[i];
        h[67] = (byte)sum;
        h[68] = (byte)(sum >> 8);
    }
}
