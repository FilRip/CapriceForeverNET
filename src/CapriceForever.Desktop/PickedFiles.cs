// Path of a file chosen in a dialog box (or dropped on the window). On the PC: its path. On Android (and iOS), the
// files chosen are not paths but documents (content://...): the emulator works on a copy in its folder, and what
// it writes in the copy (disk modified by the CPC, snapshot, recording...) is written in the document.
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
        if (item == null) return null;
        string path = item.TryGetLocalPath();
#if MOBILE
        if (path == null && item is IStorageFile file) path = LocalCopy(file);
#endif
        return path;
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

    static string LocalCopy(IStorageFile file)
    {
        try
        {
            string uri = file.Path.ToString();
            string dir = Path.Combine(CopiesFolder, Hash(uri));
            Directory.CreateDirectory(dir);
            string name = string.Concat((file.Name ?? "fichier").Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
            if (name.Length == 0) name = "fichier";
            string path = Path.Combine(dir, name);
            lock (Links)
            {
                if (Links.TryGetValue(path, out var old)) { old.Watcher.Dispose(); old.Timer.Dispose(); Links.Remove(path); }
            }
            // the content of the document (empty for a new document of a "save" dialog box)
            try
            {
                using var input = file.OpenReadAsync().GetAwaiter().GetResult();
                using var output = File.Create(path);
                input.CopyTo(output);
            }
            catch (Exception)
            {
                if (!File.Exists(path)) File.Create(path).Dispose();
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
        foreach (char c in s) { h ^= c; h *= 16777619; }
        return h.ToString("x8");
    }

    static void Watch(string path, IStorageFile file)
    {
        var link = new Link { File = file, Written = File.GetLastWriteTimeUtc(path) };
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
        lock (Links) Links[path] = link;
    }

    static void WriteBack(string path, Link link)
    {
        try
        {
            var time = File.GetLastWriteTimeUtc(path);
            if (time == link.Written) return;
            byte[] data = File.ReadAllBytes(path);
            using (var output = OpenWrite(link.File))
            {
                output.Write(data, 0, data.Length);
                if (output.CanSeek) output.SetLength(data.Length);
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
        lock (Links) links = Links.ToList();
        foreach (var (path, link) in links) WriteBack(path, link);
    }

    // ------------------------------------------------------------------ next starts
    // the disks inserted are inserted again at the next start (their copy): the document is found again by its
    // bookmark, so that what the CPC writes still goes in it

    static async Task SaveBookmark(IStorageFile file, string path)
    {
        try
        {
            if (!file.CanBookmark) return;
            string bookmark = await file.SaveBookmarkAsync();
            if (bookmark == null) return;
            lock (Links)
            {
                var index = ReadIndex();
                index[path] = bookmark;
                File.WriteAllText(IndexPath, JsonSerializer.Serialize(index));
            }
        }
        catch (Exception) { }
    }

    static Dictionary<string, string> ReadIndex()
    {
        try
        {
            if (File.Exists(IndexPath))
                return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(IndexPath)) ?? new();
        }
        catch (Exception) { }
        return new();
    }

    /// <summary>At the start: the copies are linked again to their documents.</summary>
    public static async Task Restore(IStorageProvider provider)
    {
        if (provider == null) return;
        Dictionary<string, string> index;
        lock (Links) index = ReadIndex();
        var kept = new Dictionary<string, string>();
        foreach (var (path, bookmark) in index)
        {
            if (!File.Exists(path)) continue;
            try
            {
                var file = await provider.OpenFileBookmarkAsync(bookmark);
                if (file == null) continue;
                kept[path] = bookmark;
                lock (Links) { if (Links.ContainsKey(path)) continue; }
                Watch(path, file);
            }
            catch (Exception) { }
        }
        try { lock (Links) File.WriteAllText(IndexPath, JsonSerializer.Serialize(kept)); } catch (Exception) { }
    }
#endif
}
