// Command line: CapriceForever <fichier ou dossier>
// - .dsk, .ipf, .raw: the disk in drive A; .cdt, .tzx, .csw, .wav: the tape; .sna: the snapshot; .cpr: the cartridge
//   (.zip: the file chosen in the archive), in a new machine (the media of the last session are not inserted again);
// - .bin, .bas, or a file without extension: put on a new disk (in memory, saved in the temporary folder) in drive A
//   and started (RUN"NAME.BIN), as if it had been on a disk: with its AMSDOS header (binary, BASIC: loaded at its
//   addresses), without one it is read as an ASCII file (BASIC program saved with ,A);
// - a folder: all its files on a new disk in drive A (if they fit: 178 KB and 64 entries of a DATA disk), started as
//   a disk is (the program found by the auto-start of the original, otherwise CAT).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using CapriceForever.Core.Disk;
using CapriceForever.Core.Host;

namespace CapriceForever.Desktop.Views;

public partial class MainWindow
{
    const int DataDiskKB = 178, DataDiskEntries = 64;     // capacity of a DATA disk (blocks of 1 KB, directory)

    bool _startupFileTaken;

    /// <summary>The file of the command line, once (the first start of the machine).</summary>
    string TakeStartupFile()
    {
        if (_startupFileTaken) return null;
        _startupFileTaken = true;
        var args = Program.Args.Where(a => !string.IsNullOrWhiteSpace(a)).ToArray();
        return args.Length == 1 ? args[0].Trim('"') : null;
    }

    /// <summary>Extensions started as a program on a disk (the extension on the disk: BIN, BAS or none).</summary>
    static string ProgramExtension(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".bin" => "BIN",
        ".bas" => "BAS",
        "" => "",
        _ => null,
    };

    /// <summary>Loads the file (or the folder) of the command line into the machine just started.</summary>
    public async Task OpenStartupFile(string path)
    {
        try { path = Path.GetFullPath(path.TrimEnd('\\', '/')); } catch { }
        if (Directory.Exists(path)) { await RunFolder(path); return; }
        if (!File.Exists(path) && !MediaArchive.Exists(path))
        {
            ShowMessage("Ligne de commande", $"Fichier introuvable :\n{path}");
            return;
        }
        if (ProgramExtension(path) is string ext) { await RunBinary(path, ext); return; }
        path = await ResolveArchive(path, MediaKind.Disk, MediaKind.Tape, MediaKind.Snapshot, MediaKind.Cartridge);
        if (path == null) return;
        switch (KindOf(path))
        {
            case MediaKind.Disk: await InsertDisk(Core.Host.DiskDrive.A, path, run: false); break;
            case MediaKind.Tape: await InsertTape(path, run: false); break;
            case MediaKind.Snapshot: await LoadSnapshot(path); break;
            case MediaKind.Cartridge: await InsertCartridge(path); break;
            default:
                ShowMessage("Ligne de commande", $"Format non reconnu : {Path.GetFileName(path)}\n"
                    + "Formats pris en charge : .dsk, .ipf, .raw, .cdt, .tzx, .csw, .wav, .sna, .cpr, .zip, "
                    + ".bin, .bas, un fichier sans extension ou un dossier.");
                break;
        }
        UpdateStatus();
        Screen.Focus();
    }

    /// <summary>AMSDOS name (8 letters or digits, capitals) made from a name of the PC.</summary>
    static string AmsdosName(string name, int max = 8, string empty = "PROGRAM")
    {
        // letters and digits only: they are typed by the auto-type whatever the keyboard of the CPC
        var sb = new StringBuilder();
        foreach (char c in name.ToUpperInvariant())
            if (c is >= 'A' and <= 'Z' or >= '0' and <= '9' && sb.Length < max) sb.Append(c);
        return sb.Length > 0 ? sb.ToString() : empty;
    }

    /// <summary>A file for the disk: its AMSDOS name, and its AMSDOS header renamed (a file without header is kept as it is).</summary>
    static (string Name, string Ext, byte[] Data, bool Header) DiskFile(string name, string ext, byte[] data)
    {
        bool header = AmsdosHeader.Read(data) != null;
        if (header) AmsdosHeader.Rename(data, name, ext, 0);
        return (name, ext, data, header);
    }

    /// <summary>Space taken on a DATA disk: blocks of 1 KB and directory entries (16 KB each).</summary>
    static (int KB, int Entries) DiskSpace(IEnumerable<byte[]> files)
    {
        int kb = 0, entries = 0;
        foreach (var d in files)
        {
            int blocks = Math.Max(1, (d.Length + 1023) / 1024);
            kb += blocks;
            entries += Math.Max(1, (blocks + 15) / 16);
        }
        return (kb, entries);
    }

    /// <summary>
    /// A program (.bin, .bas, no extension) started as from a disk: a new DATA disk with the file (NAME.BIN, its
    /// AMSDOS header renamed), in drive A, then a reset and RUN"NAME.BIN.
    /// </summary>
    public async Task RunBinary(string path, string ext = "BIN")
    {
        byte[] data;
        try { data = await File.ReadAllBytesAsync(path); }
        catch (Exception ex) { ShowMessage("Lecture impossible", ex.Message); return; }
        string name = AmsdosName(Path.GetFileNameWithoutExtension(path));
        var file = DiskFile(name, ext, data);
        if (DiskSpace(new[] { data }).KB > DataDiskKB)
        {
            ShowMessage(Path.GetFileName(path), $"Le fichier ne tient pas sur une disquette ({DataDiskKB} Ko au plus).");
            return;
        }
        string run = ext.Length > 0 ? $"{name}.{ext}" : name;
        if (await MakeDisk(name, new[] { (file.Name, file.Ext, file.Data) }, run, Path.GetFileName(path)) && !file.Header)
            Flash($"{Path.GetFileName(path)} n'a pas d'en-tête AMSDOS : lu comme un fichier ASCII");
    }

    /// <summary>
    /// A folder: all its files (not its sub-folders) on a new disk in drive A, started as a disk is. Nothing is done
    /// when they do not fit on a DATA disk (178 KB, 64 entries).
    /// </summary>
    public async Task RunFolder(string folder)
    {
        string[] paths;
        try { paths = Directory.GetFiles(folder).OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToArray(); }
        catch (Exception ex) { ShowMessage("Lecture impossible", ex.Message); return; }
        var files = new List<(string Name, string Ext, byte[] Data)>();
        var names = new HashSet<string>();
        foreach (string p in paths)
        {
            byte[] data;
            try { data = await File.ReadAllBytesAsync(p); }
            catch (Exception ex) { ShowMessage("Lecture impossible", $"{Path.GetFileName(p)} : {ex.Message}"); return; }
            string name = AmsdosName(Path.GetFileNameWithoutExtension(p));
            string ext = AmsdosName(Path.GetExtension(p), 3, "");
            // two files of the PC can give the same AMSDOS name: a number at the end of the second one
            for (int n = 1; !names.Add($"{name}.{ext}"); n++)
            {
                string suffix = n.ToString();
                name = AmsdosName(Path.GetFileNameWithoutExtension(p), 8 - suffix.Length) + suffix;
            }
            var f = DiskFile(name, ext, data);
            files.Add((f.Name, f.Ext, f.Data));
        }
        string folderName = Path.GetFileName(folder);
        if (files.Count == 0) { ShowMessage(folderName, "Le dossier ne contient aucun fichier."); return; }
        var (kb, entries) = DiskSpace(files.Select(f => f.Data));
        if (kb > DataDiskKB || entries > DataDiskEntries)
        {
            ShowMessage(folderName, $"Les fichiers du dossier ne tiennent pas sur une disquette : {kb} Ko et {entries} entrées "
                + $"({DataDiskKB} Ko et {DataDiskEntries} entrées au plus). Rien n'est fait.");
            return;
        }
        await MakeDisk(AmsdosName(folderName, 8, "DOSSIER"), files, null, folderName);
    }

    /// <summary>
    /// A new DATA disk with these files, saved in the temporary folder (CapriceForever\NAME.dsk) and put in drive A,
    /// then a reset and RUN"<paramref name="run"/> (null: the program found on the disk, otherwise CAT).
    /// </summary>
    async Task<bool> MakeDisk(string diskName, IEnumerable<(string Name, string Ext, byte[] Data)> files, string run, string what)
    {
        if (_profile != null && !_profile.FloppyDrive)
        {
            ShowMessage(what, "La machine n'a pas de lecteur de disquette (CPC 464 sans DDI-1) : choisissez une machine avec AMSDOS.");
            return false;
        }
        if (!await ConfirmSaveDisk(Core.Host.DiskDrive.A)) return false;
        string diskPath = Path.Combine(Path.GetTempPath(), "CapriceForever", diskName + ".dsk");
        var list = files.ToList();
        string error = await _runner.InvokeAsync(m =>
        {
            try
            {
                // the disk is made in the drive, then inserted again from its image (not "modified")
                m.InsertDisk(Core.Host.DiskDrive.A, BlankDisk.Create(BlankDiskFormat.Data), diskName + ".dsk", false);
                var fs = m.OpenFileSystem(Core.Host.DiskDrive.A, AmsdosFormat.Data);
                foreach (var f in list) fs.Write(0, f.Name, f.Ext, f.Data);
                byte[] image = m.GetDiskImage(Core.Host.DiskDrive.A);
                Directory.CreateDirectory(Path.GetDirectoryName(diskPath));
                File.WriteAllBytes(diskPath, image);
                m.InsertDisk(Core.Host.DiskDrive.A, image, diskName + ".dsk", false);
                if (run != null)
                {
                    m.Reset();
                    m.AutoType(m.AutoTypeStartBasic + $"run\"{run}\n", 100);
                }
                else RunDisk(m);
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        });
        if (error != null) { ShowMessage(what, error); return false; }
        _diskPaths[(int)Core.Host.DiskDrive.A] = diskPath;
        WriteProtectAItem.IsChecked = false;
        UpdateStatus();
        Screen.Focus();
        return true;
    }

    /// <summary>For the tests: the media text of the status bar.</summary>
    public string StatusMediaForTest => StatusMedia.Text;
}
