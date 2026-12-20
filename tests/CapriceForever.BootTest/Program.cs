// Boot test: starts a CPC 6128, runs N frames and saves a screenshot.
using System;
using System.Diagnostics;
using System.IO;
using CapriceForever.Core;
using CapriceForever.Core.Host;
using CapriceForever.Core.Imaging;

unsafe
{
    string roms = args.Length > 0 ? args[0] : "Roms";
    int frames = args.Length > 1 ? int.Parse(args[1]) : 150;
    string output = args.Length > 2 ? args[2] : "boot.png";

    CpcSettings settings = new()
    {
        CPCDevice = Environment.GetEnvironmentVariable("CPC_FR") == "1" ? Native.CPC_MODEL_6128_FR : Native.CPC_MODEL_6128_UK,
        LowerROM = File.ReadAllBytes(Path.Combine(roms, "OS6128.ROM")),
        BasicROM = File.ReadAllBytes(Path.Combine(roms, "BASIC1-1.ROM")),
        AmsdosROM = File.ReadAllBytes(Path.Combine(roms, "AMSDOS.ROM")),
    };
    // CPC_PROFILE=<file.ini> : machine profile of Caprice Forever (built-in ROMs + extension ROMs)
    string profilePath = Environment.GetEnvironmentVariable("CPC_PROFILE");
    if (!string.IsNullOrEmpty(profilePath))
    {
        System.Collections.Generic.List<string> warnings = [];
        MachineProfile profile = MachineProfile.Load(profilePath);
        settings = profile.CreateSettings(roms, warnings);
        Console.WriteLine($"Profil : {profile.Name} ({MachineProfile.DeviceNames[profile.Device]}, {profile.Brand}, CRTC {profile.CRTCType})");
        foreach (string w in warnings)
            Console.WriteLine("  ! " + w);
    }
    using CpcMachine cpc = new(settings);
    uint err = cpc.Start();
    Console.WriteLine($"Start: 0x{err:X8}");
    if (args.Length > 3 && args[3].StartsWith("zex:"))
    {
        for (int i = 0; i < 50; i++)
            cpc.RunFrame();
        Stopwatch swz = Stopwatch.StartNew();
        int e = ZexRunner.Run(cpc, args[3].Substring(4), Console.Out);
        Console.WriteLine($"ZEX terminé : {e} erreur(s) en {swz.Elapsed}");
        return;
    }
    Stopwatch sw = Stopwatch.StartNew();
    for (int i = 0; i < frames; i++)
        cpc.RunFrame();
    sw.Stop();
    string typed = args.Length > 3 ? args[3].Replace("\\n", "\r") : null;
    if (typed != null)
    {
        cpc.TypeText(typed);
        for (int i = 0; i < 50; i++)
            cpc.RunFrame();
    }
    Console.WriteLine($"{frames} images en {sw.ElapsedMilliseconds} ms ({frames * 20.0 / sw.ElapsedMilliseconds:F2}x temps réel)");
    Console.WriteLine($"PC=0x{cpc.NativeCPC->Z80->Regs.PC.UShort.l:X4}");
    PngWriter.Save(output, cpc.ScreenBits, CpcMachine.ScreenWidth, CpcMachine.ScreenHeight, cpc.ScreenBytesRow);
    Console.WriteLine("Capture : " + Path.GetFullPath(output));
}
