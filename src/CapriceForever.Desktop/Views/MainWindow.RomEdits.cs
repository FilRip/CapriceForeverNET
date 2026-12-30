// The ROMs changed in the window Mémoire or the Z80 debugger (CpcMachine.UserEdits.cs): asked for each ROM at its first
// change, the answer kept for the session until the ROMs change (Machine > Réglages de la machine, another profile of
// the menu Machine, a snapshot), but a blank ROM (made to be written in) is never asked for; a ROM modified is offered to be saved into a file, chosen
// by the user (never written over the ROM it came from), when the machine is going to read its ROMs again (another
// ROM in Machine > Réglages de la machine, another profile, a snapshot, the emulator closed).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using CapriceForever.Core.Host;

namespace CapriceForever.Desktop.Views;

public partial class MainWindow
{
    /// <summary>The ROMs the user agreed to change (their blocks), until the ROMs of the machine change.</summary>
    readonly HashSet<int> _romWritesAllowed = [];

    /// <summary>The ROM of this block can be changed (the user agreed for it in this session, or it is a blank ROM).</summary>
    public bool RomWritesAllowed(int block) => _romWritesAllowed.Contains(block) || IsBlankRom(block);

    /// <summary>A blank ROM put by Machine > Réglages de la machine (made to be written in: nothing asked).</summary>
    bool IsBlankRom(int block)
    {
        int rom = CpcMachine.UpperRomOfBlock(block);
        string[] roms = _profile?.UpperROMs;
        return rom >= 0 && roms != null && rom < roms.Length && roms[rom] == MachineProfile.DefaultBlankRom;
    }

    /// <summary>The first change of a ROM: the user agrees (kept for this ROM until the ROMs change) or not.</summary>
    public async Task<bool> ConfirmRomWrite(int block, string name)
    {
        if (RomWritesAllowed(block))
            return true;
        int answer = await Ask(Lang.T("Main.RomWriteTitle"), Lang.F("Main.RomWriteQuestion", name), Lang.T("Main.RomWriteAllow"), Lang.T("Main.Cancel"));
        if (answer != 0)
            return false;
        _romWritesAllowed.Add(block);
        return true;
    }

    /// <summary>The ROMs of the machine change (settings, profile, snapshot): asked again for each one.</summary>
    void ForgetRomWritesAllowed() => _romWritesAllowed.Clear();

    /// <summary>Writes a ROM into a file chosen by the user (suggested: its name, "modifiée", in the ROMs folder).</summary>
    public async Task<bool> SaveRomAs(string name, byte[] data)
    {
        string safe = string.Concat((name ?? "ROM").Select(c => char.IsLetterOrDigit(c) ? c : '_')).Trim('_');
        while (safe.Contains("__"))
            safe = safe.Replace("__", "_");
        string path = await PickSaveFile(Lang.F("Main.RomSaveTitle", name), $"{safe}_{Lang.T("Main.RomModifiedSuffix")}.rom",
            new FilePickerFileType("ROM (*.rom, *.bin)") { Patterns = ["*.rom", "*.bin"] }, _settings.RomsDirectory);
        if (path == null)
            return false;
        try
        {
            await File.WriteAllBytesAsync(path, data);
            Flash(Lang.F("Main.RomSaved", Path.GetFileName(path)));
            return true;
        }
        catch (Exception ex)
        {
            ShowMessage("ROM", ex.Message);
            return false;
        }
    }

    /// <summary>The ROMs modified: saved (into a new file) or not, one by one. False if the user cancels.</summary>
    async Task<bool> ConfirmSaveRoms()
    {
        List<(int Block, string Name, byte[] Data)> roms = await _runner.InvokeAsync(m => m.ModifiedRoms());
        if (roms == null || roms.Count == 0)
            return true;
        foreach ((int block, string name, byte[] data) in roms)
        {
            int answer = await Ask(Lang.T("Main.RomModified"), Lang.F("Main.RomModifiedSave", name),
                Lang.T("Main.RomSaveAs"), Lang.T("Main.DonTSave"), Lang.T("Main.Cancel"));
            if (answer == 2 || answer < 0)
                return false;
            if (answer == 0 && !await SaveRomAs(name, data))
                return false;          // the choice of the file cancelled: nothing lost
        }
        _runner.Post(m => m.ForgetRomEdits());
        return true;
    }
}
