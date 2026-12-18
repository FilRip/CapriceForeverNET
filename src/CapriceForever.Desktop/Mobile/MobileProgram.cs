// Android (and iOS later): no command line; Program.cs (Main of the PC) is not in the application.
#if MOBILE
using System;

namespace CapriceForever.Desktop;

internal static class Program
{
    public static string[] Args { get; } = Array.Empty<string>();
}
#endif
