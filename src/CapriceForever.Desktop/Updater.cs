// Aide > Vérifier les mises à jour (Windows and Linux; macOS: the application is a signed bundle, Android and iOS:
// their stores). The last release of GitHub gives its version (tag vX.Y) and its packages; the one of this system
// is the .zip (Windows) or .tar.gz (Linux) whose name has "win" or "linux" and "x64" or "arm"
// (CapriceForever-1.5-win-x64.zip, CapriceForever-1.5-linux-arm64.tar.gz: packaging/*/build.*).
// Installation: the files of the package take the place of those of the folder of the program. A file in use (the
// program itself, its libraries) cannot be overwritten but can be renamed: each old file becomes name.old-update
// (deleted at the next start), the new one is copied in its place; on an error, everything goes back. Then the
// program closes (as by Fichier > Quitter: the disks, the settings...) and starts again (Program.Main).
#if !MOBILE
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Formats.Tar;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace CapriceForever.Desktop;

public static partial class Updater
{
    public const string Repository = "FilRip/CapriceForeverNET";
    const string OldSuffix = ".old-update";

    // GitHub; for the tests, a local server (environment variable CAPRICEFOREVER_UPDATE_TEST=http://127.0.0.1:port:
    // the API at /api/..., the pages at /...)
    static readonly string TestServer = Environment.GetEnvironmentVariable("CAPRICEFOREVER_UPDATE_TEST")?.TrimEnd('/');
    static string Site => TestServer ?? "https://github.com";
    static string Api => TestServer != null ? TestServer + "/api" : "https://api.github.com";

    /// <summary>The automatic update exists on this system (Windows, Linux).</summary>
    public static bool Supported => OperatingSystem.IsWindows() || OperatingSystem.IsLinux();

    /// <summary>"win" or "linux".</summary>
    public static string SystemKey => OperatingSystem.IsWindows() ? "win" : "linux";

    /// <summary>"x64" or "arm".</summary>
    public static string ArchitectureKey =>
        RuntimeInformation.ProcessArchitecture is Architecture.Arm64 or Architecture.Arm ? "arm" : "x64";

    // ------------------------------------------------------------------ the last release
    static HttpClient NewClient()
    {
        HttpClient http = new(new HttpClientHandler { AllowAutoRedirect = true }) { Timeout = TimeSpan.FromMinutes(10) };
        // GitHub refuses the requests without User-Agent
        http.DefaultRequestHeaders.UserAgent.ParseAdd("CapriceForeverNET-Updater");
        return http;
    }

    /// <summary>The last release of GitHub (its version, its package for this system).</summary>
    public static async Task<Release> FindLatestAsync(CancellationToken ct)
    {
        using HttpClient http = NewClient();
        try
        {
            // the API of GitHub: the tag and the files of the release
            using HttpRequestMessage req = new(HttpMethod.Get, $"{Api}/repos/{Repository}/releases/latest");
            req.Headers.Accept.ParseAdd("application/vnd.github+json");
            using HttpResponseMessage resp = await http.SendAsync(req, ct);
            if (resp.IsSuccessStatusCode)
            {
                using JsonDocument doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
                string tag = doc.RootElement.GetProperty("tag_name").GetString();
                string page = doc.RootElement.TryGetProperty("html_url", out JsonElement h) ? h.GetString() : $"{Site}/{Repository}/releases/tag/{tag}";
                List<(string Name, string Url)> assets = [];
                if (doc.RootElement.TryGetProperty("assets", out JsonElement list))
                    foreach (JsonElement a in list.EnumerateArray())
                        assets.Add((a.GetProperty("name").GetString(), a.GetProperty("browser_download_url").GetString()));
                return Make(tag, page, assets);
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception)
        {
        }

        // without the API (its number of requests is limited): /releases/latest goes to the page of the last
        // release, whose address ends with its tag; its files are listed by /releases/expanded_assets/<tag>
        using HttpResponseMessage latest = await http.GetAsync($"{Site}/{Repository}/releases/latest", ct);
        latest.EnsureSuccessStatusCode();
        Uri final = latest.RequestMessage?.RequestUri ?? throw new InvalidDataException();
        string lastTag = Uri.UnescapeDataString(final.Segments[^1].TrimEnd('/'));
        string html = await http.GetStringAsync($"{Site}/{Repository}/releases/expanded_assets/{Uri.EscapeDataString(lastTag)}", ct);
        List<(string, string)> found = Regex.Matches(html, "href=\"(?<u>/[^\"]+/releases/download/[^\"]+)\"")
            .Select(m => System.Net.WebUtility.HtmlDecode(m.Groups["u"].Value)).Distinct()
            .Select(u => (Uri.UnescapeDataString(u[(u.LastIndexOf('/') + 1)..]), Site + u)).ToList();
        return Make(lastTag, final.ToString(), found);
    }

    static Release Make(string tag, string page, List<(string Name, string Url)> assets)
    {
        Version version = ParseVersion(tag) ?? throw new InvalidDataException(Lang.F("Update.BadVersion", tag));
        string name = ChooseAsset(assets.Select(a => a.Name), SystemKey, ArchitectureKey);
        return new Release(version, tag, page, name, name == null ? null : assets.First(a => a.Name == name).Url);
    }

    /// <summary>The package of a system ("win"/"linux") and a processor ("x64"/"arm"): .zip or .tar.gz; null: none.</summary>
    public static string ChooseAsset(IEnumerable<string> names, string system, string architecture)
    {
        bool Archive(string n) => n.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) || n.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase);
        bool Has(string n, string part) => n.Contains(part, StringComparison.OrdinalIgnoreCase);
        List<string> candidates = names.Where(n => n != null && Archive(n) && Has(n, system)).ToList();
        // "x64": not the ARM one ("arm64" does not contain "x64", but be careful with names like "x64-arm64")
        IEnumerable<string> match = architecture == "arm"
            ? candidates.Where(n => Has(n, "arm"))
            : candidates.Where(n => Has(n, "x64") && !Has(n, "arm"));
        // Windows: a .zip; Linux: a .tar.gz rather than a .zip if both are there
        return match.OrderBy(n => system == "linux" ? (n.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                                                     : (n.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ? 0 : 1))
            .FirstOrDefault();
    }

    /// <summary>"v1.5", "1.5.2"... as a version (missing numbers: 0); null: not a version.</summary>
    public static Version ParseVersion(string text)
    {
        Match m = Regex.Match(text ?? "", @"\d+(\.\d+){0,3}");
        return m.Success && Version.TryParse(m.Value.Contains('.') ? m.Value : m.Value + ".0", out Version v) ? Normalize(v) : null;
    }

    /// <summary>1.5 = 1.5.0 = 1.5.0.0 (Version says 1.5 &lt; 1.5.0).</summary>
    public static Version Normalize(Version v) =>
        new(v.Major, Math.Max(v.Minor, 0), Math.Max(v.Build, 0), Math.Max(v.Revision, 0));

    public static Version CurrentVersion => ParseVersion(Views.MainWindow.AppVersion) ?? new Version(0, 0, 0, 0);

    // ------------------------------------------------------------------ download, installation
    /// <summary>Downloads the package into a temporary folder; <paramref name="progress"/>: bytes received, total (0: unknown).</summary>
    public static async Task<string> DownloadAsync(Release r, IProgress<(long Done, long Total)> progress, CancellationToken ct)
    {
        string folder = Path.Combine(Path.GetTempPath(), "CapriceForever-update-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(folder);
        string file = Path.Combine(folder, r.AssetName);
        using HttpClient http = NewClient();
        using HttpResponseMessage resp = await http.GetAsync(r.AssetUrl, HttpCompletionOption.ResponseHeadersRead, ct);
        resp.EnsureSuccessStatusCode();
        long total = resp.Content.Headers.ContentLength ?? 0;
        await using (Stream src = await resp.Content.ReadAsStreamAsync(ct))
        await using (FileStream dst = File.Create(file))
        {
            byte[] buffer = new byte[81920];
            long done = 0;
            int n;
            while ((n = await src.ReadAsync(buffer, ct)) > 0)
            {
                await dst.WriteAsync(buffer.AsMemory(0, n), ct);
                done += n;
                progress?.Report((done, total));
            }
        }
        return file;
    }

    /// <summary>
    /// Unpacks the package next to it and returns the folder of the program in it (the one with the executable
    /// <paramref name="exeName"/>: the packages have a folder CapriceForever-version-system).
    /// </summary>
    public static string Extract(string archive, string exeName)
    {
        string dir = Path.Combine(Path.GetDirectoryName(archive)!, "files");
        if (Directory.Exists(dir))
            Directory.Delete(dir, true);
        Directory.CreateDirectory(dir);
        if (archive.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            ZipFile.ExtractToDirectory(archive, dir, true);
        else
        {
            using FileStream fs = File.OpenRead(archive);
            using GZipStream gz = new(fs, CompressionMode.Decompress);
            TarFile.ExtractToDirectory(gz, dir, true);
        }
        string exe = Directory.GetFiles(dir, exeName, SearchOption.AllDirectories)
            .OrderBy(p => p.Count(c => c == Path.DirectorySeparatorChar)).FirstOrDefault();
        return exe == null ? throw new InvalidDataException(Lang.F("Update.NoProgramInPackage", exeName)) : Path.GetDirectoryName(exe);
    }

    /// <summary>
    /// The files of <paramref name="newFolder"/> take the place of those of <paramref name="appFolder"/> (the old ones
    /// renamed .old-update, deleted at the next start); the other files of the folder (snapshots, themes of the
    /// user...) stay. On an error, everything goes back as it was, and the error goes on.
    /// </summary>
    public static int Install(string newFolder, string appFolder)
    {
        // can the folder be written? (C:\Program Files without the rights of administrator...)
        string probe = Path.Combine(appFolder, ".update-test-" + Guid.NewGuid().ToString("N")[..8]);
        File.WriteAllText(probe, "");
        File.Delete(probe);

        List<(string Target, string Old)> done = [];
        try
        {
            foreach (string src in Directory.GetFiles(newFolder, "*", SearchOption.AllDirectories))
            {
                string target = Path.Combine(appFolder, Path.GetRelativePath(newFolder, src));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                string old = null;
                if (File.Exists(target))
                {
                    old = target + OldSuffix;
                    for (int i = 2; File.Exists(old); i++)
                    {
                        // an old one still there (not deleted at the last start): deleted, or another name
                        try
                        {
                            File.Delete(old);
                        }
                        catch (Exception)
                        {
                            old = target + OldSuffix + i;
                        }
                    }
                    File.Move(target, old);
                }
                done.Add((target, old));
                File.Copy(src, target, false);
                // Linux: the executables stay executable
                if (!OperatingSystem.IsWindows() && old != null)
                {
                    UnixFileMode mode = File.GetUnixFileMode(old);
                    File.SetUnixFileMode(target, File.GetUnixFileMode(target) | (mode & (UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute)));
                }
            }
            return done.Count;
        }
        catch (Exception)
        {
            // back as before
            for (int i = done.Count - 1; i >= 0; i--)
            {
                (string target, string old) = done[i];
                try
                {
                    if (File.Exists(target))
                        File.Delete(target);
                    if (old != null)
                        File.Move(old, target);
                }
                catch (Exception)
                {
                }
            }
            throw;
        }
    }

    /// <summary>At the start: the old files of the last update (.old-update) are deleted (those still in use stay).</summary>
    public static void DeleteOldFiles(string appFolder = null)
    {
        try
        {
            foreach (string f in Directory.GetFiles(appFolder ?? AppContext.BaseDirectory, "*" + OldSuffix + "*", SearchOption.AllDirectories))
                try
                {
                    File.Delete(f);
                }
                catch (Exception)
                {
                }
        }
        catch (Exception)
        {
        }
    }

    /// <summary>The temporary folder of a download (after the installation or on an error).</summary>
    public static void DeleteDownload(string archive)
    {
        try
        {
            if (archive != null)
                Directory.Delete(Path.GetDirectoryName(archive)!, true);
        }
        catch (Exception)
        {
        }
    }

    // ------------------------------------------------------------------ restart
    /// <summary>Set after an installation: Program.Main starts the program again once it is closed.</summary>
    public static bool RestartPending { get; set; }

    /// <summary>Starts the program again (the new one), from its folder.</summary>
    public static void StartAgain()
    {
        string exe = Environment.ProcessPath;
        if (exe == null)
            return;
        ProcessStartInfo info = new(exe) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe)! };
        // "dotnet CapriceForever.dll" (development): the dll again
        if (Path.GetFileNameWithoutExtension(exe).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            info.ArgumentList.Add(typeof(Updater).Assembly.Location);
        Process.Start(info);
    }
}
#endif
