// The disks and the tape in the drives when the emulator was closed are inserted again at the next start
// (only their paths are kept in settings.json, the images are read again from their files). A file that cannot
// be found any more (moved, removable drive) is reported and left out.
using System;
using System.Collections.Generic;
using Avalonia.Threading;
using CapriceForever.Core.Host;

namespace CapriceForever.Desktop.Views;

public partial class MainWindow
{
    /// <summary>Action inserting the saved media into the first machine (run on the emulation thread).</summary>
    Action<CpcMachine> RestoreMedia()
    {
        string[] disks = [_settings.DiskA, _settings.DiskB];
        string tape = _settings.Tape;
        List<string> missing = [];
        string[] found = new string[2];
        for (int d = 0; d < 2; d++)
        {
            if (string.IsNullOrEmpty(disks[d]))
                continue;
            if (MediaArchive.Exists(disks[d]))
                found[d] = disks[d];
            else
                missing.Add(Lang.F("Main.Drive2", (DiskDrive)d, disks[d].Replace('|', '\\')));
        }
        string foundTape = null;
        if (!string.IsNullOrEmpty(tape))
        {
            if (MediaArchive.Exists(tape))
                foundTape = tape;
            else
                missing.Add(Lang.F("Main.Tape4", tape.Replace('|', '\\')));
        }
        if (missing.Count > 0)
            Dispatcher.UIThread.Post(() => ShowMessage(Lang.T("Main.DisksTape"),
                Lang.T("Main.TheseFilesInsertedLastClosingWereNot") + string.Join("\n", missing)),
                DispatcherPriority.Background);
        if (found[0] == null && found[1] == null && foundTape == null)
            return null;

        return m =>
        {
            List<string> errors = [];
            string[] inserted = new string[2];
            bool[] readOnly = new bool[2];
            for (int d = 0; d < 2; d++)
            {
                if (found[d] == null)
                    continue;
                try
                {
                    readOnly[d] = MediaArchive.IsReadOnly(found[d]);
                    m.InsertDisk((DiskDrive)d, MediaArchive.Read(found[d]), MediaArchive.DisplayName(found[d]), readOnly[d]);
                    inserted[d] = found[d];
                }
                catch (Exception ex)
                {
                    errors.Add(Lang.F("Main.Drive2", (DiskDrive)d, ex.Message));
                }
            }
            string insertedTape = null;
            if (foundTape != null)
            {
                try
                {
                    m.InsertTape(MediaArchive.Read(foundTape), MediaArchive.DisplayName(foundTape));
                    insertedTape = foundTape;
                }
                catch (Exception ex)
                {
                    errors.Add(Lang.F("Main.Tape4", ex.Message));
                }
            }
            Dispatcher.UIThread.Post(() =>
            {
                for (int d = 0; d < 2; d++)
                    if (inserted[d] != null && _diskPaths[d] == null)
                    {
                        _diskPaths[d] = inserted[d];
                        (d == 0 ? WriteProtectAItem : WriteProtectBItem).IsChecked = readOnly[d];
                    }
                if (insertedTape != null && _tapePath == null)
                    _tapePath = insertedTape;
                UpdateStatus();
                if (errors.Count > 0)
                    ShowMessage(Lang.T("Main.DisksTape"), Lang.T("Main.CannotReadN2") + string.Join("\n", errors));
            });
        };
    }
}
