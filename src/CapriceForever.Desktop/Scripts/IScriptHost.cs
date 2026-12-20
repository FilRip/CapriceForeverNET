using CapriceForever.Core.Host;

namespace CapriceForever.Desktop.Scripts;

/// <summary>What the commands need from the emulator (implemented by the main window).</summary>
public interface IScriptHost
{
    /// <summary>Full path of a file named in a script (relative: next to the script, then to the media).</summary>
    string ResolvePath(string name);
    void InsertDisk(CpcMachine m, DiskDrive drive, string path);
    void EjectDisk(CpcMachine m, DiskDrive drive);
    void SwapDisks(CpcMachine m);
    void InsertTape(CpcMachine m, string path);
    void RecordTape(CpcMachine m, string path);
    void SetWriteProtected(CpcMachine m, DiskDrive drive, bool value);
    void SetTurbo(bool on);
    void SetSpeed(int percent);
    void SetPaused(bool paused);
    bool IsPaused { get; }
    void Exit(int code);
    void LoadSnapshot(string path);
    void SetMouseDevice(CpcMouseDevice device);
    void Message(string text);
    void LoadProfile(string name);
    /// <summary>savedrivea / savedriveb: the disk written to its file (or to <paramref name="path"/>, not null).</summary>
    void SaveDisk(CpcMachine m, DiskDrive drive, string path);
    void SetAudioVolume(int percent);
    /// <summary>A key of the PC (Windows virtual key code, modifiers 1 Shift, 2 Ctrl, 4 Alt) pressed or released.</summary>
    void PcKey(int virtualKey, int modifiers, bool down);
}
