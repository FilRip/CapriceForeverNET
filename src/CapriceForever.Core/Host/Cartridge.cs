// CapriceForever.Core - CPC+ / GX4000 cartridges (.cpr), port of TEmulator::LoadCartridge; the .xpr and .cro
// (and the CPR of more than 32 banks) whose program changes the 512 KB it sees: CartridgeImage.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CapriceForever.Core.Host;

public static class Cartridge
{
    /// <summary>System cartridge of the CPC+ (BASIC, AMSDOS and Burnin' Rubber) of the original, searched in the ROMs folder.</summary>
    public const string SystemCartridge = "CPC_PLUS.CPR";

    // System cartridges built into the emulator (like "Default BASIC" for the ROMs), one per language
    public const string BuiltInUK = "Default CPC+ UK";
    public const string BuiltInFR = "Default CPC+ FR";
    public const string BuiltInSP = "Default CPC+ SP";
    public static readonly string[] BuiltInNames = [BuiltInFR, BuiltInUK, BuiltInSP];

    /// <summary>Name of a built-in cartridge, as shown ("Système CPC+ français (intégrée)").</summary>
    public static string BuiltInLabel(string name) => BuiltInResource(name) switch
    {
        "CPC_PLUS_FR" => Lang.T("Cartridge.FrenchCPCSystemBuilt"),
        "CPC_PLUS_SP" => Lang.T("Cartridge.SpanishCPCSystemBuilt"),
        "CPC_PLUS_UK" => Lang.T("Cartridge.EnglishCPCSystemBuilt"),
        _ => null,
    };

    /// <summary>A cartridge built into the emulator ("Default CPC+ FR"...).</summary>
    public static bool IsBuiltIn(string name) => BuiltInResource(name) != null;

    static string BuiltInResource(string name)
    {
        name = name?.Trim();
        if (string.Equals(name, BuiltInUK, StringComparison.OrdinalIgnoreCase))
            return "CPC_PLUS_UK";
        if (string.Equals(name, BuiltInFR, StringComparison.OrdinalIgnoreCase))
            return "CPC_PLUS_FR";
        if (string.Equals(name, BuiltInSP, StringComparison.OrdinalIgnoreCase))
            return "CPC_PLUS_SP";
        return null;
    }

    /// <summary>The file of a built-in cartridge (.cpr).</summary>
    public static byte[] ReadBuiltIn(string name)
    {
        string resource = BuiltInResource(name) ?? throw new ArgumentException(Lang.T("Cartridge.UnknownInternalCartridge") + name);
        using Stream st = typeof(Cartridge).Assembly.GetManifestResourceStream("Roms." + resource + ".cpr")
            ?? throw new FileNotFoundException(Lang.T("Cartridge.InternalCartridgeMissing") + resource);
        byte[] data = new byte[st.Length];
        st.ReadExactly(data);
        return data;
    }

    /// <summary>The built-in system cartridge of the language of a machine (French, Spanish, English otherwise).</summary>
    public static string BuiltInFor(int device) => device switch
    {
        Native.PLUS_MODEL_464_FR or Native.PLUS_MODEL_6128_FR
            or Native.CPC_MODEL_464_FR or Native.CPC_MODEL_664_FR or Native.CPC_MODEL_6128_FR => BuiltInFR,
        Native.PLUS_MODEL_464_SP or Native.PLUS_MODEL_6128_SP
            or Native.CPC_MODEL_464_SP or Native.CPC_MODEL_6128_SP => BuiltInSP,
        _ => BuiltInUK,
    };

    /// <summary>A system cartridge (built-in, or CPC_PLUS.CPR of the original): not a game.</summary>
    public static bool IsSystem(string name) =>
        IsBuiltIn(name) || (name != null && MediaArchive.DisplayName(name).Equals(SystemCartridge, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Reads the 16 Ko pages of a cartridge: RIFF "AMS!" file with "cbNN" chunks, otherwise a raw binary
    /// cut into 16 Ko pages (like the original); an .xpr or a .cro: the pages the Plus sees at the start.
    /// </summary>
    public static byte[][] Read(byte[] data) => ReadImage(data, out _);

    /// <summary>The pages the Plus sees at the start, and the cartridge as its file holds it (CartridgeImage).</summary>
    public static byte[][] ReadImage(byte[] data, out CartridgeImage image)
    {
        image = CartridgeImage.Load(data);
        return [.. image.Window];
    }

    /// <summary>
    /// Finds a cartridge file named in a profile ("Cartridges\Game.cpr", a full path, or a plain name):
    /// searched from the Caprice Forever folder (parent of the ROMs folder), then in the ROMs folder.
    /// </summary>
    public static string Find(string name, string romsDirectory)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Equals("None", StringComparison.OrdinalIgnoreCase))
            return null;
        if (MediaArchive.IsInArchive(name))
            return MediaArchive.Exists(name) ? name : null;
        name = PathCase.Normalize(name);
        if (Path.IsPathRooted(name) && !PathCase.IsWindowsRooted(name))
            return PathCase.FindFile(null, name);
        if (PathCase.IsWindowsRooted(name))
            name = Path.GetFileName(name.Replace('\\', '/'));   // C:\... (Windows) on Linux: the file alone
        List<string> dirs = [];
        if (!string.IsNullOrEmpty(romsDirectory))
        {
            DirectoryInfo parent = Directory.GetParent(Path.TrimEndingDirectorySeparator(romsDirectory));
            if (parent != null)
                dirs.Add(parent.FullName);
            dirs.Add(romsDirectory);
            if (parent != null)
                dirs.Add(Path.Combine(parent.FullName, "Cartridges"));
        }
        dirs.Add(AppContext.BaseDirectory);
        foreach (string dir in dirs)
        {
            // case-insensitive search (Linux)
            string found = PathCase.FindFile(dir, name) ?? PathCase.FindFile(dir, Path.GetFileName(name));
            if (found != null)
                return found;
        }
        return null;
    }
}
