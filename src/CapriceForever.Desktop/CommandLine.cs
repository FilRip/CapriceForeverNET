// Parameters of the command line, as those of the original Caprice Forever (TFormMain):
//   CapriceForever /DriveA="fichier" /DriveB="fichier" /Tape="fichier" /SNA="fichier" /Settings="fichier"
//                  /Cartridge="fichier" /Script="fichier" /Command="commande BASIC" /Minimized /Fullscreen /Windowed
//                  /KeyboardAsJoystick /Turbo /Quiet /HideAll /HideMenu /NoSettingsUpdate /NewDiskData
//                  /ImportFile="fichier" /ImportFileNoHeader="fichier"  [fichiers...]
// The names are not case sensitive; "-Turbo" and "--Turbo" are taken as "/Turbo" (the usual forms on Linux, where a path
// also starts with "/": an argument that is an existing file or folder is always a file). On Windows the command line is cut as the original does (GetCommandParamList):
// spaces separate the parameters out of quotes, two quotes inside quotes give one ( /Command="RUN""DISC.BIN" ).
using System;
using System.Collections.Generic;
using System.Text;

namespace CapriceForever.Desktop;

public sealed class CommandLine
{
    public string DriveA, DriveB, Tape, Snapshot, Settings, Cartridge, Script, Command, ImportFile;
    public bool Minimized, Fullscreen, Windowed, KeyboardAsJoystick, Turbo, Quiet, HideAll, NoSettingsUpdate, NewDiskData;
    /// <summary>/HideMenu (not in the original): the menu bar hidden at the start (F1 shows it).</summary>
    public bool HideMenu;
    public bool ImportKeepHeader = true;
    /// <summary>Arguments that are not parameters: files (or a folder).</summary>
    public List<string> Files { get; } = [];
    /// <summary>Parameters not recognised (reported).</summary>
    public List<string> Unknown { get; } = [];

    /// <summary>At least one parameter (or file).</summary>
    public bool Any => Files.Count > 0 || DriveA != null || DriveB != null || Tape != null || Snapshot != null || Settings != null
                       || Cartridge != null || Script != null || Command != null || ImportFile != null || Minimized || Fullscreen
                       || Windowed || KeyboardAsJoystick || Turbo || Quiet || HideAll || HideMenu || NoSettingsUpdate || NewDiskData;

    /// <summary>Only one file: the simple case (CapriceForever jeu.dsk), the file is loaded without being started.</summary>
    public bool SingleFile => Files.Count == 1 && !HasOptions;

    public bool HasOptions => DriveA != null || DriveB != null || Tape != null || Snapshot != null || Settings != null
                              || Cartridge != null || Script != null || Command != null || ImportFile != null || Minimized
                              || Fullscreen || Windowed || KeyboardAsJoystick || Turbo || Quiet || HideAll || HideMenu || NoSettingsUpdate || NewDiskData;

    /// <summary>The command line of the process (without the executable).</summary>
    public static CommandLine FromProcess(string[] args)
    {
        // Windows: the raw command line, cut as the original (the quotes doubled inside a quoted text)
        if (OperatingSystem.IsWindows() && Environment.CommandLine is string raw && raw.Length > 0)
        {
            List<string> list = Split(raw);
            if (list.Count > 0)
                list.RemoveAt(0);                // the executable
            return Parse(list);
        }
        return Parse(args ?? Array.Empty<string>());
    }

    /// <summary>GetCommandParamList of the original.</summary>
    public static List<string> Split(string line)
    {
        List<string> list = [];
        StringBuilder param = new();
        int quotes = 0;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '"')
            {
                if (i + 1 < line.Length && line[i + 1] == '"' && (quotes & 1) == 1)
                {
                    param.Append('"');
                    i++;
                }
                else
                    quotes++;
            }
            else if (c == ' ' && (quotes & 1) == 0)
            {
                if (param.Length > 0)
                {
                    list.Add(param.ToString());
                    param.Clear();
                }
            }
            else
                param.Append(c);
        }
        if (param.Length > 0)
            list.Add(param.ToString());
        return list;
    }

    public static CommandLine Parse(IEnumerable<string> arguments)
    {
        CommandLine c = new();
        foreach (string raw in arguments)
        {
            string a = raw?.Trim();
            if (string.IsNullOrEmpty(a))
                continue;
            string lower = a.ToLowerInvariant();
            if (lower.StartsWith("--"))
                lower = "/" + lower[2..];
            else if (lower.StartsWith('-'))
                lower = "/" + lower[1..];
            if (lower.StartsWith('/') && !OperatingSystem.IsWindows() && (System.IO.File.Exists(a) || System.IO.Directory.Exists(a)))
                lower = "";                                         // a path of Linux, not a parameter
            string Value() => a[(a.IndexOf('=') + 1)..].Trim().Trim('"');
            // "/DriveA=..." (a value) or "/Turbo" (alone)
            bool Is(string name) => name.EndsWith('=') ? lower.StartsWith(name, StringComparison.Ordinal) : lower == name;
            if (Is("/drivea="))
                c.DriveA = Value();
            else if (Is("/driveb="))
                c.DriveB = Value();
            else if (Is("/tape="))
                c.Tape = Value();
            else if (Is("/sna="))
                c.Snapshot = Value();
            else if (Is("/cartridge="))
                c.Cartridge = Value();
            else if (Is("/settings="))
                c.Settings = Value();
            else if (Is("/command="))
                c.Command = a[(a.IndexOf('=') + 1)..];      // as it is (quotes of the BASIC)
            else if (Is("/script="))
                c.Script = Value();
            else if (Is("/importfilenoheader="))
            {
                c.ImportFile = Value();
                c.ImportKeepHeader = false;
            }
            else if (Is("/importfile="))
            {
                c.ImportFile = Value();
                c.ImportKeepHeader = true;
            }
            else if (Is("/fullscreen"))
                c.Fullscreen = true;
            else if (Is("/windowed"))
                c.Windowed = true;
            else if (Is("/minimized"))
                c.Minimized = true;
            else if (Is("/keyboardasjoystick"))
                c.KeyboardAsJoystick = true;
            else if (Is("/turbo"))
                c.Turbo = true;
            else if (Is("/quiet"))
                c.Quiet = true;
            else if (Is("/hideall"))
                c.HideAll = true;
            else if (Is("/hidemenu"))
                c.HideMenu = true;
            else if (Is("/nosettingsupdate"))
                c.NoSettingsUpdate = true;
            else if (Is("/newdiskdata"))
                c.NewDiskData = true;
            else if (lower.StartsWith('/') && lower.Length > 1 && char.IsLetter(lower[1]) && !System.IO.File.Exists(a) && !System.IO.Directory.Exists(a)
                     && (OperatingSystem.IsWindows() || lower.IndexOf('/', 1) < 0))
                c.Unknown.Add(a);                                   // a parameter of another version (/Symbols...)
            else
                c.Files.Add(a.Trim('"'));
        }
        return c;
    }
}
