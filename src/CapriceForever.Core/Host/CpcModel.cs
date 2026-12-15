// CapriceForever.Core - Machine models and their ROM files.
using System;
using System.Collections.Generic;
using System.IO;

namespace CapriceForever.Core.Host;

/// <summary>A machine model the emulator can start, with the ROM files it needs.</summary>
public sealed class CpcModel
{
    public string Name { get; init; }
    public int Device { get; init; }
    public string LowerRom { get; init; }
    public string BasicRom { get; init; }
    /// <summary>AMSDOS ROM (upper ROM 7), null when the machine has no disc drive.</summary>
    public string AmsdosRom { get; init; }
    public bool Use64kExtension { get; init; }

    public override string ToString() => Name;

    public static readonly IReadOnlyList<CpcModel> All = new[]
    {
        new CpcModel { Name = "CPC 464 UK", Device = Native.CPC_MODEL_464_UK, LowerRom = "OS464.ROM", BasicRom = "BASIC1-0.ROM" },
        new CpcModel { Name = "CPC 664 UK", Device = Native.CPC_MODEL_664_UK, LowerRom = "OS664.ROM", BasicRom = "BASIC664.ROM", AmsdosRom = "AMSDOS.ROM" },
        new CpcModel { Name = "CPC 6128 UK", Device = Native.CPC_MODEL_6128_UK, LowerRom = "OS6128.ROM", BasicRom = "BASIC1-1.ROM", AmsdosRom = "AMSDOS.ROM", Use64kExtension = true },
        new CpcModel { Name = "CPC 6128 FR", Device = Native.CPC_MODEL_6128_FR, LowerRom = "OS6128-AZERTY.rom", BasicRom = "BASIC1-1-AZERTY.ROM", AmsdosRom = "AMSDOS.ROM", Use64kExtension = true },
    };

    /// <summary>Builds the engine settings, reading the ROM files from <paramref name="romsDirectory"/>.</summary>
    public CpcSettings CreateSettings(string romsDirectory)
    {
        return new CpcSettings
        {
            CPCDevice = Device,
            Use64kMemoryExtension = Use64kExtension,
            LowerROM = ReadRom(romsDirectory, LowerRom),
            BasicROM = ReadRom(romsDirectory, BasicRom),
            AmsdosROM = AmsdosRom == null ? null : ReadRom(romsDirectory, AmsdosRom),
        };
    }

    static byte[] ReadRom(string dir, string name)
    {
        string path = Path.Combine(dir, name);
        if (!File.Exists(path))
        {
            // case insensitive search (Linux)
            foreach (var f in Directory.EnumerateFiles(dir))
                if (string.Equals(Path.GetFileName(f), name, StringComparison.OrdinalIgnoreCase)) { path = f; break; }
        }
        if (!File.Exists(path)) throw new FileNotFoundException("ROM introuvable : " + name, path);
        return File.ReadAllBytes(path);
    }

    /// <summary>
    /// Looks for a "Roms" folder next to the executable, then in each parent folder.
    /// </summary>
    public static string FindRomsDirectory(string start)
    {
        var dir = new DirectoryInfo(start);
        while (dir != null)
        {
            var candidate = Path.Combine(dir.FullName, "Roms");
            if (Directory.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }
        return null;
    }
}
