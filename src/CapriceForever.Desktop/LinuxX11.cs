// Linux (X11): the atoms of the clipboard created before Avalonia starts.
// Avalonia only looks up these atoms (XInternAtoms "only if exists"): in a bare X session where no other program made
// them (the emulator alone on a kiosk, a fresh Xvfb), CLIPBOARD would be 0 and nothing could be copied. A connection
// is kept open for the life of the program, so the X server does not forget them.
using System;
using System.Runtime.InteropServices;

namespace CapriceForever.Desktop;

static class LinuxX11
{
    [DllImport("libX11.so.6")] static extern IntPtr XOpenDisplay(IntPtr name);
    [DllImport("libX11.so.6")] static extern IntPtr XInternAtom(IntPtr display, string name, bool onlyIfExists);
    [DllImport("libX11.so.6")] static extern int XFlush(IntPtr display);

    static IntPtr _display;

    static readonly string[] ClipboardAtoms =
    [
        "CLIPBOARD", "CLIPBOARD_MANAGER", "SAVE_TARGETS", "TARGETS", "MULTIPLE", "UTF8_STRING", "UTF16_STRING",
        "OEMTEXT", "UNICODETEXT", "ATOM_PAIR", "INCR",
    ];

    public static void PrepareClipboard()
    {
        if (!OperatingSystem.IsLinux() || string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")))
            return;
        try
        {
            _display = XOpenDisplay(IntPtr.Zero);
            if (_display == IntPtr.Zero)
                return;
            foreach (string name in ClipboardAtoms)
                XInternAtom(_display, name, false);
            XFlush(_display);
        }
        catch (Exception) { /* no libX11 (Wayland only): nothing to do */ }
    }
}
