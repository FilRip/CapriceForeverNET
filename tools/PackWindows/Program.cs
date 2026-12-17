// PackWindows: the archive of the Windows version.
//   PackWindows <publish folder> <LISEZMOI.txt> <license file> <archive.zip> <name of the top folder>
// The archive holds <top folder>/CapriceForever.exe and the files next to it, LISEZMOI.txt and LICENSE.txt
// (line ends of Windows, so that Notepad of the old Windows shows them well).
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

if (args.Length != 5)
{
    Console.Error.WriteLine("PackWindows <dossier publié> <LISEZMOI.txt> <licence> <archive.zip> <dossier racine>");
    return 1;
}
string publish = Path.GetFullPath(args[0]), readme = args[1], license = args[2], archive = args[3], top = args[4];
if (!File.Exists(Path.Combine(publish, "CapriceForever.exe")))
{
    Console.Error.WriteLine($"{publish} : CapriceForever.exe introuvable (dotnet publish -r win-x64 ?)");
    return 1;
}

static byte[] WindowsText(string path) =>
    Encoding.UTF8.GetBytes(File.ReadAllText(path).Replace("\r\n", "\n").Replace("\n", "\r\n"));

Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(archive)));
if (File.Exists(archive)) File.Delete(archive);
int count = 0;
using (var zip = ZipFile.Open(archive, ZipArchiveMode.Create))
{
    foreach (var f in Directory.EnumerateFiles(publish, "*", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal))
    {
        string name = top + "/" + Path.GetRelativePath(publish, f).Replace('\\', '/');
        zip.CreateEntryFromFile(f, name, CompressionLevel.SmallestSize);
        count++;
    }
    void Text(string source, string name)
    {
        if (!File.Exists(source)) return;
        var entry = zip.CreateEntry(top + "/" + name, CompressionLevel.SmallestSize);
        entry.LastWriteTime = File.GetLastWriteTime(source);
        using var s = entry.Open();
        s.Write(WindowsText(source));
        count++;
    }
    Text(readme, "LISEZMOI.txt");
    Text(license, "LICENSE.txt");
}
Console.WriteLine($"{archive} : {count} fichiers, {new FileInfo(archive).Length / 1048576.0:0.0} Mo");
return 0;
