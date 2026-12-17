// PackLinux: the archive of the Linux version.
//   PackLinux <publish folder> <packaging/linux folder> <license file> <archive.tar.gz> <name of the top folder>
// The archive holds <top folder>/app (the published files), the launcher, install.sh, uninstall.sh, the menu entry,
// the file types, the icons, LISEZMOI.txt and the license; the programs are executable (rights 755).
using System;
using System.Collections.Generic;
using System.Formats.Tar;
using System.IO;
using System.IO.Compression;
using System.Linq;

const UnixFileMode Exec = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
                          | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute;
const UnixFileMode Plain = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead;

if (args.Length != 5)
{
    Console.Error.WriteLine("PackLinux <dossier publié> <dossier packaging/linux> <licence> <archive.tar.gz> <dossier racine>");
    return 1;
}
string publish = Path.GetFullPath(args[0]), packaging = Path.GetFullPath(args[1]), license = args[2], archive = args[3], top = args[4];
if (!File.Exists(Path.Combine(publish, "CapriceForever")))
{
    Console.Error.WriteLine($"{publish} : CapriceForever introuvable (dotnet publish -r linux-x64 ?)");
    return 1;
}

// executables: the program, the scripts, the native host of .NET
var executables = new HashSet<string>(StringComparer.Ordinal) { "app/CapriceForever", "capriceforever", "install.sh", "uninstall.sh" };
var entries = new List<(string Name, string Source)>();
foreach (var f in Directory.EnumerateFiles(publish, "*", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal))
    entries.Add(("app/" + Path.GetRelativePath(publish, f).Replace('\\', '/'), f));
foreach (var name in new[] { "capriceforever", "install.sh", "uninstall.sh", "capriceforever.desktop", "capriceforever-mime.xml", "LISEZMOI.txt" })
    entries.Add((name, Path.Combine(packaging, name)));
foreach (var f in Directory.EnumerateFiles(Path.Combine(packaging, "icons"), "*.png").OrderBy(f => f, StringComparer.Ordinal))
    entries.Add(("icons/" + Path.GetFileName(f), f));
if (File.Exists(license)) entries.Add(("LICENSE", license));

Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(archive)));
using (var file = File.Create(archive))
using (var gzip = new GZipStream(file, CompressionLevel.SmallestSize))
using (var tar = new TarWriter(gzip, TarEntryFormat.Pax))
{
    var dirs = new HashSet<string>(StringComparer.Ordinal);
    void Dir(string path)
    {
        if (string.IsNullOrEmpty(path) || !dirs.Add(path)) return;
        Dir(Path.GetDirectoryName(path)?.Replace('\\', '/'));
        tar.WriteEntry(new PaxTarEntry(TarEntryType.Directory, top + "/" + path + "/") { Mode = Exec, ModificationTime = DateTimeOffset.Now });
    }
    tar.WriteEntry(new PaxTarEntry(TarEntryType.Directory, top + "/") { Mode = Exec, ModificationTime = DateTimeOffset.Now });
    foreach (var (name, source) in entries)
    {
        Dir(Path.GetDirectoryName(name)?.Replace('\\', '/'));
        byte[] data = File.ReadAllBytes(source);
        // the scripts written on Windows: line ends of Linux
        if (name.EndsWith(".sh") || name == "capriceforever" || name.EndsWith(".desktop") || name.EndsWith(".xml") || name.EndsWith(".txt"))
            data = System.Text.Encoding.UTF8.GetBytes(System.Text.Encoding.UTF8.GetString(data).Replace("\r\n", "\n"));
        var entry = new PaxTarEntry(TarEntryType.RegularFile, top + "/" + name)
        {
            Mode = executables.Contains(name) ? Exec : Plain,
            ModificationTime = File.GetLastWriteTimeUtc(source),
            DataStream = new MemoryStream(data),
        };
        tar.WriteEntry(entry);
    }
}
Console.WriteLine($"{archive} : {entries.Count} fichiers, {new FileInfo(archive).Length / 1048576.0:0.0} Mo");
return 0;
