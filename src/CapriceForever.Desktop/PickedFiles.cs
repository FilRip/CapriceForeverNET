// Path of a file chosen in a dialog box (or dropped on the window). On the PC: its path. On Android and iOS, the
// files chosen are not paths but documents (content://... on Android; on iOS, files of other applications or of
// iCloud, open only through their "security scope"): the emulator works on a copy in its folder, and what it
// writes in the copy (disk modified by the CPC, snapshot, recording...) is written in the document.
// iOS: its "save" dialog box only exports a copy of an empty file, which the emulator could then not write (a
// disk changed later by the CPC...): the files saved go in the Documents folder of the application, which the Files
// app shows (Sur mon iPhone > Caprice Forever), from where they can be moved.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;

namespace CapriceForever.Desktop;

public static class PickedFiles
{
    /// <summary>Path of the file (or folder), null if it has none.</summary>
    public static string LocalPath(this IStorageItem item)
    {
        if (item == null)
            return null;
        string path = item.TryGetLocalPath();
#if MOBILE
        // iOS: a path outside the folder of the application can not be read as it is (a folder chosen there: none)
        if (path != null && OperatingSystem.IsIOS() && !InsideApplication(path))
            path = null;
        if (path == null && item is IStorageFile file)
            path = LocalCopy(file);
#endif
        return path;
    }

    /// <summary>
    /// Like SaveFilePickerAsync; on iOS (or without "save" dialog box), the file is made in the Documents folder of
    /// the application, under the name proposed (made unique).
    /// </summary>
    public static Task<IStorageFile> SaveFileAsync(this IStorageProvider provider, FilePickerSaveOptions options)
    {
#if MOBILE
        if (!provider.CanSave || OperatingSystem.IsIOS())
            return SaveInDocuments(provider, options);
#endif
        return provider.SaveFilePickerAsync(options);
    }

#if MOBILE
    /// <summary>Opens a document to write it from its start, replacing its content (the platform can put its own).</summary>
    public static Func<IStorageFile, Stream> OpenWrite { get; set; } = f => f.OpenWriteAsync().GetAwaiter().GetResult();

    /// <summary>Folder of the copies.</summary>
    public static string CopiesFolder => Path.Combine(AppSettings.Folder, "Fichiers");
    static string IndexPath => Path.Combine(CopiesFolder, "documents.json");

    static readonly Dictionary<string, Link> Links = new(StringComparer.Ordinal);

    sealed class Link
    {
        public IStorageFile File;
        public FileSystemWatcher Watcher;
        public Timer Timer;
        public DateTime Written;          // last write in the copy given to the document
    }

    /// <summary>A name without the characters that a file name can not have ("fichier" if nothing is left).</summary>
    static string SafeName(string name)
    {
        name = string.Concat((name ?? "").Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).Trim();
        return name.Length == 0 ? "fichier" : name;
    }

    static string LocalCopy(IStorageFile file)
    {
        try
        {
            string uri = file.Path.ToString();
            string dir = Path.Combine(CopiesFolder, Hash(uri));
            Directory.CreateDirectory(dir);
            string name = SafeName(file.Name);
            string path = Path.Combine(dir, name);
            lock (Links)
                if (Links.TryGetValue(path, out Link old))
                {
                    old.Watcher.Dispose();
                    old.Timer.Dispose();
                    Links.Remove(path);
                }
            // the content of the document (empty for a new document of a "save" dialog box)
            try
            {
                using Stream input = file.OpenReadAsync().GetAwaiter().GetResult();
                using FileStream output = File.Create(path);
                input.CopyTo(output);
            }
            catch (Exception)
            {
                if (!File.Exists(path))
                    File.Create(path).Dispose();
            }
            Watch(path, file);
            _ = SaveBookmark(file, path);
            return path;
        }
        catch (Exception)
        {
            return null;
        }
    }

    static string Hash(string s)
    {
        uint h = 2166136261;
        foreach (char c in s)
        {
            h ^= c;
            h *= 16777619;
        }
        return h.ToString("x8");
    }

    static void Watch(string path, IStorageFile file)
    {
        Link link = new() { File = file, Written = File.GetLastWriteTimeUtc(path) };
        link.Timer = new Timer(_ => WriteBack(path, link), null, Timeout.Infinite, Timeout.Infinite);
        link.Watcher = new FileSystemWatcher(Path.GetDirectoryName(path), Path.GetFileName(path))
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
        };
        // a file is written in several times: the document is written 1 s after the last change
        FileSystemEventHandler changed = (_, _) => link.Timer.Change(1000, Timeout.Infinite);
        link.Watcher.Changed += changed;
        link.Watcher.Created += changed;
        link.Watcher.Renamed += (_, _) => link.Timer.Change(1000, Timeout.Infinite);
        link.Watcher.EnableRaisingEvents = true;
        lock (Links)
            Links[path] = link;
    }

    static void WriteBack(string path, Link link)
    {
        try
        {
            DateTime time = File.GetLastWriteTimeUtc(path);
            if (time == link.Written)
                return;
            byte[] data = File.ReadAllBytes(path);
            using (Stream output = OpenWrite(link.File))
            {
                output.Write(data, 0, data.Length);
                if (output.CanSeek)
                    output.SetLength(data.Length);
            }
            link.Written = time;
        }
        catch (Exception)
        {
            // the document can no longer be written (permission lost...): the copy keeps the changes
        }
    }

    /// <summary>Writes now the copies changed (the application goes in the background or quits).</summary>
    public static void Flush()
    {
        List<KeyValuePair<string, Link>> links;
        lock (Links)
            links = Links.ToList();
        foreach ((string path, Link link) in links)
            WriteBack(path, link);
    }

    // ------------------------------------------------------------------ iOS
    /// <summary>iOS: a file was saved in the Documents folder (its name), to tell it to the user.</summary>
    public static Action<string> SavedInDocuments { get; set; }

    /// <summary>The paths of iOS are given with or without "/private" before "/var/...": the same file.</summary>
    static string WithoutPrivate(string path) => path.StartsWith("/private/", StringComparison.Ordinal) ? path[8..] : path;

    /// <summary>In the folder of the application (iOS: its container, where all can be read and written).</summary>
    static bool InsideApplication(string path)
    {
        try
        {
            string home = WithoutPrivate(Path.GetFullPath(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))).TrimEnd('/') + "/";
            return home.Length > 1 && WithoutPrivate(Path.GetFullPath(path)).StartsWith(home, StringComparison.Ordinal);
        }
        catch (Exception)
        {
            return false;
        }
    }

    static async Task<IStorageFile> SaveInDocuments(IStorageProvider provider, FilePickerSaveOptions options)
    {
        try
        {
            string folder = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            Directory.CreateDirectory(folder);
            string name = SafeName(options?.SuggestedFileName);
            string ext = options?.DefaultExtension?.TrimStart('.');
            if (Path.GetExtension(name).Length == 0 && !string.IsNullOrEmpty(ext))
                name += "." + ext;
            // never over a file already there (a snapshot of the same game...): "name (2).ext"
            string path = Path.Combine(folder, name);
            for (int i = 2; File.Exists(path); i++)
                path = Path.Combine(folder, $"{Path.GetFileNameWithoutExtension(name)} ({i}){Path.GetExtension(name)}");
            File.Create(path).Dispose();
            IStorageFile file = await provider.TryGetFileFromPathAsync(new Uri(path));
            if (file != null)
                SavedInDocuments?.Invoke(Path.GetFileName(path));
            return file;
        }
        catch (Exception)
        {
            return null;
        }
    }

    // ------------------------------------------------------------------ next starts
    // the disks inserted are inserted again at the next start (their copy): the document is found again by its
    // bookmark, so that what the CPC writes still goes in it

    static async Task SaveBookmark(IStorageFile file, string path)
    {
        try
        {
            if (!file.CanBookmark)
                return;
            string bookmark = await file.SaveBookmarkAsync();
            if (bookmark == null)
                return;
            lock (Links)
            {
                Dictionary<string, string> index = ReadIndex();
                index[path] = bookmark;
                File.WriteAllText(IndexPath, JsonSerializer.Serialize(index, AppJson.Default.DictionaryStringString));
            }
        }
        catch (Exception)
        {
        }
    }

    static Dictionary<string, string> ReadIndex()
    {
        try
        {
            if (File.Exists(IndexPath))
                return JsonSerializer.Deserialize(File.ReadAllText(IndexPath), AppJson.Default.DictionaryStringString) ?? [];
        }
        catch (Exception)
        {
        }
        return [];
    }

    /// <summary>At the start: the copies are linked again to their documents.</summary>
    public static async Task Restore(IStorageProvider provider)
    {
        if (provider == null)
            return;
        Dictionary<string, string> index;
        lock (Links)
            index = ReadIndex();
        Dictionary<string, string> kept = [];
        foreach ((string path, string bookmark) in index)
        {
            if (!File.Exists(path))
                continue;
            try
            {
                IStorageBookmarkFile file = await provider.OpenFileBookmarkAsync(bookmark);
                if (file == null)
                    continue;
                kept[path] = bookmark;
                lock (Links)
                    if (Links.ContainsKey(path))
                        continue;
                Watch(path, file);
            }
            catch (Exception)
            {
            }
        }
        try
        {
            lock (Links)
                File.WriteAllText(IndexPath, JsonSerializer.Serialize(kept, AppJson.Default.DictionaryStringString));
        }
        catch (Exception)
        {
        }
    }
#endif
}
