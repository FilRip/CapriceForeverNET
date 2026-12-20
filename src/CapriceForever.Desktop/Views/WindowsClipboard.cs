// Image in the clipboard of Windows. Avalonia puts a bitmap in the clipboard only as PNG, a format that Paint and
// many programs do not read: the image is given here as a DIB (CF_DIB, the format of every Windows program, as the
// original did with TBitmap::SaveToClipboardFormat), and as PNG too for the programs that prefer it.
using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace CapriceForever.Desktop.Views;

static class WindowsClipboard
{
    const uint CF_DIB = 8;
    const uint GMEM_MOVEABLE = 0x0002;

    [DllImport("user32.dll", SetLastError = true)] static extern bool OpenClipboard(IntPtr hWndNewOwner);
    [DllImport("user32.dll", SetLastError = true)] static extern bool CloseClipboard();
    [DllImport("user32.dll", SetLastError = true)] static extern bool EmptyClipboard();
    [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetClipboardData(uint uFormat, IntPtr hMem);
    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern uint RegisterClipboardFormat(string lpszFormat);
    [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr GlobalAlloc(uint uFlags, UIntPtr dwBytes);
    [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr GlobalLock(IntPtr hMem);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool GlobalUnlock(IntPtr hMem);
    [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr GlobalFree(IntPtr hMem);

    /// <summary>
    /// Puts an image (0x00RRGGBB, line after line from the top) in the clipboard as DIB and as PNG
    /// (<paramref name="png"/>, may be null). <paramref name="owner"/>: handle of the window.
    /// </summary>
    public static void SetImage(IntPtr owner, uint[] pixels, int w, int h, byte[] png)
    {
        // DIB: BITMAPINFOHEADER then the lines from the bottom, 32 bits BGRx
        byte[] dib = new byte[40 + w * h * 4];
        BitConverter.GetBytes(40).CopyTo(dib, 0);           // biSize
        BitConverter.GetBytes(w).CopyTo(dib, 4);            // biWidth
        BitConverter.GetBytes(h).CopyTo(dib, 8);            // biHeight (> 0: bottom-up)
        BitConverter.GetBytes((short)1).CopyTo(dib, 12);    // biPlanes
        BitConverter.GetBytes((short)32).CopyTo(dib, 14);   // biBitCount
        BitConverter.GetBytes(0).CopyTo(dib, 16);           // biCompression = BI_RGB
        BitConverter.GetBytes(w * h * 4).CopyTo(dib, 20);   // biSizeImage
        BitConverter.GetBytes(3780).CopyTo(dib, 24);        // 96 dpi
        BitConverter.GetBytes(3780).CopyTo(dib, 28);
        for (int y = 0; y < h; y++)
        {
            int dst = 40 + (h - 1 - y) * w * 4;
            for (int x = 0; x < w; x++)
            {
                uint c = pixels[y * w + x];
                dib[dst++] = (byte)c;                 // B
                dib[dst++] = (byte)(c >> 8);          // G
                dib[dst++] = (byte)(c >> 16);         // R
                dib[dst++] = 0;
            }
        }

        // the clipboard may be busy (another program reads it): a few tries
        bool open = false;
        for (int i = 0; i < 10 && !(open = OpenClipboard(owner)); i++)
            Thread.Sleep(20);
        if (!open)
            throw new InvalidOperationException(Lang.T("sClipboard.ClipboardUsedAnotherProgram"));
        try
        {
            if (!EmptyClipboard())
                throw new InvalidOperationException(Lang.T("sClipboard.CannotEmptyClipboard"));
            Put(CF_DIB, dib);
            if (png != null)
            {
                uint pngFormat = RegisterClipboardFormat("PNG");
                if (pngFormat != 0)
                    Put(pngFormat, png);
            }
        }
        finally
        {
            CloseClipboard();
        }
    }

    static void Put(uint format, byte[] data)
    {
        IntPtr mem = GlobalAlloc(GMEM_MOVEABLE, (UIntPtr)(uint)data.Length);
        if (mem == IntPtr.Zero)
            throw new OutOfMemoryException();
        IntPtr p = GlobalLock(mem);
        Marshal.Copy(data, 0, p, data.Length);
        GlobalUnlock(mem);
        if (SetClipboardData(format, mem) == IntPtr.Zero)
        {
            GlobalFree(mem);                          // still ours when SetClipboardData fails
            throw new InvalidOperationException(Lang.F("sClipboard.SetClipboardDataFailedError", Marshal.GetLastWin32Error()));
        }
    }
}
