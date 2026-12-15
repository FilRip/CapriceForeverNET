// User settings of the desktop application (stored as JSON in the user's profile).
using System;
using System.IO;
using System.Text.Json;

namespace CapriceForever.Desktop;

public sealed class AppSettings
{
    public string Model { get; set; } = "CPC 6128 FR";
    /// <summary>Current machine profile (built-in or .ini).</summary>
    public Core.Host.MachineProfile Profile { get; set; }
    public string RomsDirectory { get; set; }
    public bool Smooth { get; set; } = true;
    public bool Muted { get; set; }
    public double Volume { get; set; } = 1.0;
    public double Gain { get; set; } = 2.0;
    public bool KeyboardJoystick { get; set; }
    public bool StartIsSpace { get; set; } = true;

    static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CapriceForever", "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings();
        }
        catch (Exception) { }
        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception) { }
    }
}
