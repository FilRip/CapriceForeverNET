// Scripts of Cheats > Scripts: port of TFormCheatScripts::ExecuteScript / OnCPCEvent and of the TCheatAction*
// classes of Caprice Forever. A script is a list of lines "command=parameters" (";" starts a comment), a line
// ":name" gives a label to the next command (target of the branches of diff=, equal=, drivemotor=...).
// The script runs on the emulation thread, once per frame of the CPC (CYCLES_PER_SECOND = 50, i.e. EC_CYCLE_COUNT):
// the commands that end at once follow one another in the same frame, wait=, autotypeandwait= and pause wait.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

using CapriceForever.Core.Disk;
using CapriceForever.Core.Host;

namespace CapriceForever.Desktop.Scripts;

public sealed partial class CheatScript
{

    readonly List<Action> _actions = [];
    int _index;
    bool _started;
    readonly IScriptHost _host;

    public IReadOnlyList<Action> Actions => _actions;
    public List<string> Warnings { get; } = [];
    public bool Running { get; private set; }
    /// <summary>Line (from 1) of the command running, 0 when none.</summary>
    public int CurrentLine => Running && _index < _actions.Count ? _actions[_index].Line : 0;
    public string CurrentText => Running && _index < _actions.Count ? _actions[_index].Text : null;
    /// <summary>The script stopped (end of the list, end, exit, error): message for the window.</summary>
    public event System.Action<string> Finished;

    internal IScriptHost Host => _host;
    internal bool NoScreenshot;
    /// <summary>resumescriptatreset: a reset of the user (menu, F5) does not stop the script.</summary>
    public bool ResumeAtReset { get; internal set; }

    public CheatScript(string text, IScriptHost host)
    {
        _host = host;
        Parse(text);
    }

    // ------------------------------------------------------------------ parsing
    static int ParseNumber(string s)
    {
        s = s.Trim();
        if (s.StartsWith("&"))
            return int.Parse(s[1..].Trim(), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        if (s.StartsWith("#") || s.StartsWith("$"))
            return int.Parse(s[1..].Trim(), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            return int.Parse(s[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return int.Parse(s, CultureInfo.InvariantCulture);
    }

    /// <summary>The parameters (after "=", up to the comment).</summary>
    static string Param(string line, bool keepComment = false)
    {
        int eq = line.IndexOf('=');
        string p = eq < 0 ? "" : line[(eq + 1)..];
        if (!keepComment)
        {
            int c = p.IndexOf(';');
            if (c >= 0)
                p = p[..c];
        }
        return p.Trim();
    }

    /// <summary>"a,b,c:label" -> parts and label.</summary>
    static (string[] Parts, string Label) Split(string p)
    {
        string label = null;
        int colon = p.LastIndexOf(':');
        if (colon >= 0 && !(colon == 1 && p.Length > 2 && (p[2] == '\\' || p[2] == '/')))     // not "C:\..."
        {
            label = p[(colon + 1)..].Trim();
            p = p[..colon];
        }
        string[] parts = p.Split(',');
        for (int i = 0; i < parts.Length; i++)
            parts[i] = parts[i].Trim();
        return (parts, label);
    }

    void Parse(string text)
    {
        string label = null;
        string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        for (int n = 0; n < lines.Length; n++)
        {
            string command = lines[n].Trim();
            if (command.Length == 0 || command.StartsWith(";"))
                continue;
            if (command.StartsWith(":"))
            {
                label = command[1..];
                int c = label.IndexOf(';');
                label = (c >= 0 ? label[..c] : label).Trim();
                continue;
            }
            Action action;
            try
            {
                action = Create(command);
            }
            catch (Exception)
            {
                action = null;
            }
            if (action == null)
            {
                Warnings.Add(Lang.F("CheatScript.LineNotKnownCommandIgnored", n + 1, command));
                continue;
            }
            action.Line = n + 1;
            action.Text = command;
            action.Label = label;
            label = null;
            _actions.Add(action);
        }
        // empty command for a label at the end
        if (label != null)
            _actions.Add(new Nothing { Label = label, Line = lines.Length, Text = ":" + label });
    }

    static bool Is(string lower, string name) => lower.StartsWith(name, StringComparison.Ordinal);

    Action Create(string command)
    {
        string lower = command.ToLowerInvariant();
        // goto label (also goto=label, goto:label): jump without condition (not in the original)
        if (lower.StartsWith("goto") && command.Length > 4 && (command[4] == ' ' || command[4] == '=' || command[4] == ':' || command[4] == '\t'))
        {
            string target = command[5..];
            int c = target.IndexOf(';');
            target = (c >= 0 ? target[..c] : target).Trim();
            return target.Length == 0 ? null : new Goto(target);
        }
        // the longest names first (same order of tests as TFormCheatScripts::ExecuteScript)
        if (Is(lower, "keydown="))
            return new KeyDown(ParseNumber(Param(command)));
        if (Is(lower, "keyup="))
        {
            string p = Param(command);
            return p.ToLowerInvariant() == "all" ? new KeyUp(-1) : new KeyUp(ParseNumber(p));
        }
        if (Is(lower, "autotypeandwait="))
            return new AutoType(Param(command, keepComment: true), wait: true);
        if (Is(lower, "autotype="))
            return new AutoType(Param(command, keepComment: true), wait: false);
        if (Is(lower, "wait="))
            return new Wait(ParseNumber(Param(command)));
        if (Is(lower, "poke="))
        {
            (string[] p, string _) = Split(Param(command));
            return new Poke(ParseNumber(p[0]), ParseNumber(p[1]));
        }
        if (Is(lower, "exit="))
            return new Exit(ParseNumber(Param(command)));
        if (Is(lower, "noscreenshot"))
            return new NoScreenshotAction();
        if (Is(lower, "screenshotmode2="))
            return new Screenshot(Param(command), mode2: true);
        if (Is(lower, "screenshot="))
            return new Screenshot(Param(command), mode2: false);
        if (Is(lower, "screendiffmode2="))
        {
            (string[] p, string l) = Split(Param(command));
            return new ScreenDiff(p[0], l, mode2: true);
        }
        if (Is(lower, "screendiff="))
        {
            (string[] p, string l) = Split(Param(command));
            return new ScreenDiff(p[0], l, mode2: false);
        }
        if (Is(lower, "diff=") || Is(lower, "equal="))
        {
            (string[] p, string l) = Split(Param(command));
            if (p.Length < 3 || string.IsNullOrEmpty(l))
                return null;
            return new Compare(ParseNumber(p[0]), ParseNumber(p[1]), ParseNumber(p[2]), l, equal: Is(lower, "equal="));
        }
        if (Is(lower, "swapdrives"))
            return new Simple((m, s) => s.Host.SwapDisks(m));
        if (Is(lower, "flipsides"))
            return new Simple((m, s) => m.SetDiskFlipped(DiskDrive.A, !m.IsDiskFlipped(DiskDrive.A)));
        if (Is(lower, "pause"))
            return new Pause();
        if (Is(lower, "end"))
            return new End();
        if (Is(lower, "resumescriptatreset"))
            return new Simple((m, s) => s.ResumeAtReset = true);
        if (Is(lower, "reset"))
            return new Simple((m, s) => m.Reset());
        if (Is(lower, "savedrivea") || Is(lower, "savedriveb"))
        {
            // savedrivea, or savedrivea=file (under another name) — not in the original
            DiskDrive drive = lower[9] == 'a' ? DiskDrive.A : DiskDrive.B;
            string f = command.Length > 10 && command[10] == '=' ? Param(command) : null;
            return new Simple((m, s) => s.Host.SaveDisk(m, drive, f != null && f.Length > 0 ? s.Host.ResolvePath(f) : null));
        }
        if (Is(lower, "drivea_wp="))
        {
            bool v = ParseNumber(Param(command)) != 0;
            return new Simple((m, s) => s.Host.SetWriteProtected(m, DiskDrive.A, v));
        }
        if (Is(lower, "driveb_wp="))
        {
            bool v = ParseNumber(Param(command)) != 0;
            return new Simple((m, s) => s.Host.SetWriteProtected(m, DiskDrive.B, v));
        }
        if (Is(lower, "drivea="))
        {
            string f = Param(command);
            return new Simple((m, s) => s.Host.InsertDisk(m, DiskDrive.A, s.Host.ResolvePath(f)));
        }
        if (Is(lower, "driveb="))
        {
            string f = Param(command);
            return new Simple((m, s) => s.Host.InsertDisk(m, DiskDrive.B, s.Host.ResolvePath(f)));
        }
        if (Is(lower, "drivemotor="))
        {
            (string[] p, string l) = Split(Param(command));
            return new Test(l, OnOff(p[0]), m => m.DriveMotorOn);
        }
        if (Is(lower, "tape="))
        {
            string f = Param(command);
            return new Simple((m, s) => s.Host.InsertTape(m, s.Host.ResolvePath(f)));
        }
        if (Is(lower, "tapeplay"))
            return new Simple((m, s) =>
            {
                if (m.IsTapeInserted)
                    m.PlayTape();
            });
        if (Is(lower, "tapestop"))
            return new Simple((m, s) => m.StopTape());
        if (Is(lower, "taperecord="))
        {
            (string[] p, string _) = Split(Param(command));
            string f = p[0];
            return new Simple((m, s) => s.Host.RecordTape(m, s.Host.ResolvePath(f)));
        }
        if (Is(lower, "tapemotor="))
        {
            (string[] p, string l) = Split(Param(command));
            return new Test(l, OnOff(p[0]), m => m.IsTapeMotorOn);
        }
        if (Is(lower, "tapecounter="))
        {
            int c = ParseNumber(Param(command));
            if (c < 0 || c >= 1000)
                return null;
            return new Simple((m, s) => m.SetTapePositionMs(c * 3000L));
        }
        if (Is(lower, "mf2stop"))
            return new Simple((m, s) => m.StopMultiface2());
        if (Is(lower, "mf2reset"))
            return new Simple((m, s) => m.Reset());
        if (Is(lower, "ejecta"))
            return new Simple((m, s) => s.Host.EjectDisk(m, DiskDrive.A));
        if (Is(lower, "ejectb"))
            return new Simple((m, s) => s.Host.EjectDisk(m, DiskDrive.B));
        if (Is(lower, "copyfile="))
            return new CopyFile(Param(command));
        if (Is(lower, "mousepos=") || Is(lower, "mousedown=") || Is(lower, "mouseup="))
        {
            // X from 0 to 767 and Y from 0 to 271: pixels of the CPC screen (mode 2 width, one per line)
            (string[] p, string _) = Split(Param(command));
            double x = ParseNumber(p[0]) / (double)CpcMachine.VisibleWidth, y = ParseNumber(p[1]) / (double)CpcMachine.VisibleHeight;
            if (x < 0 || y < 0)
                return null;
            if (Is(lower, "mousepos="))
                return new Simple((m, s) => m.MouseMove(x, y));
            bool down = Is(lower, "mousedown=");
            return new Simple((m, s) =>
            {
                m.MouseMove(x, y);
                m.MouseButtonChanged(CpcMouseButton.Left, down, x, y);
            });
        }
        if (Is(lower, "winkeydown=") || Is(lower, "winkeyup="))
        {
            (string[] p, string _) = Split(Param(command));
            int key = ParseNumber(p[0]), mods = p.Length > 1 && p[1].Length > 0 ? ParseNumber(p[1]) : 0;
            if (key <= 0)
                return null;
            bool down = Is(lower, "winkeydown=");
            return new Simple((m, s) => s.Host.PcKey(key, mods, down));
        }
        if (Is(lower, "sectorflagsa="))
        {
            // C,H,R,N:ST1,ST2
            string p = Param(command);
            int colon = p.IndexOf(':');
            if (colon < 0)
                return null;
            string[] chrn = p[..colon].Split(',');
            string[] st = p[(colon + 1)..].Split(',');
            if (chrn.Length < 4 || st.Length < 2)
                return null;
            byte c = (byte)ParseNumber(chrn[0]), h = (byte)ParseNumber(chrn[1]), r = (byte)ParseNumber(chrn[2]), n = (byte)ParseNumber(chrn[3]);
            byte st1 = (byte)ParseNumber(st[0]), st2 = (byte)ParseNumber(st[1]);
            return new Simple((m, s) => m.SetSectorFlags(DiskDrive.A, c, h, r, n, st1, st2));
        }
        if (Is(lower, "loadprofile="))
        {
            string name = Param(command);
            if (name.Length == 0)
                return null;
            return new Simple((m, s) => s.Host.LoadProfile(name));
        }
        if (Is(lower, "audiovolume="))
        {
            int v = ParseNumber(Param(command));
            return new Simple((m, s) => s.Host.SetAudioVolume(v));
        }
        if (Is(lower, "mouse="))
        {
            CpcMouseDevice device = Param(command).ToLowerInvariant() switch
            {
                "lightpen" => CpcMouseDevice.Lightpen,
                "magnum" => CpcMouseDevice.MagnumLightPhaser,
                "gunstick" => CpcMouseDevice.GunStick,
                "westphaser" => CpcMouseDevice.WestPhaser,
                "none" or "off" => CpcMouseDevice.None,
                _ => CpcMouseDevice.Symbiface,
            };
            return new Simple((m, s) => s.Host.SetMouseDevice(device));
        }
        if (Is(lower, "pressedkeyscount="))
        {
            (string p, string l) = SplitComma(Param(command));
            int n = ParseNumber(p);
            return new Branch(l, m => m.PressedKeysCount != n);
        }
        if (Is(lower, "cpckeypressed="))
        {
            (string p, string l) = SplitComma(Param(command));
            int k = ParseNumber(p);
            return new Branch(l, m => !m.IsMatrixKeyPressed(Matrix(k)));
        }
        if (Is(lower, "keyshiftpressed="))
        {
            (string p, string l) = SplitComma(Param(command));
            bool v = ParseNumber(p) != 0;
            return new Branch(l, m => m.IsMatrixKeyPressed(Core.Native.CPC_KBD_SHIFT) != v);
        }
        if (Is(lower, "keyctrlpressed="))
        {
            (string p, string l) = SplitComma(Param(command));
            bool v = ParseNumber(p) != 0;
            return new Branch(l, m => m.IsMatrixKeyPressed(Core.Native.CPC_KBD_CTRL) != v);
        }
        if (Is(lower, "refreshdisplay"))
            return new Nothing();
        if (Is(lower, "noprinter"))
            return new Simple((m, s) => m.SetPrinterConnected(false));
        if (Is(lower, "notape"))
            return new Simple((m, s) => m.SetTapeConnected(false));
        if (Is(lower, "loadsna="))
        {
            string f = Param(command);
            return new Simple((m, s) => s.Host.LoadSnapshot(s.Host.ResolvePath(f)));
        }
        if (Is(lower, "savesna="))
        {
            string f = Param(command);
            return new Simple((m, s) => File.WriteAllBytes(s.Host.ResolvePath(f), m.SaveSnapshot()));
        }
        if (Is(lower, "tape2wav="))
            return new TapeConvert(Param(command), CpcMachine.TapeSamplesToWav);
        if (Is(lower, "tape2csw="))
            return new TapeConvert(Param(command), CpcMachine.TapeSamplesToCsw);
        if (Is(lower, "tape2ppi="))
            return new TapeConvert(Param(command), CpcMachine.TapeSamplesToPpi);
        if (Is(lower, "fullspeed"))
            return new Simple((m, s) => s.Host.SetTurbo(true));
        if (Is(lower, "realspeed"))
            return new Simple((m, s) =>
            {
                s.Host.SetTurbo(false);
                s.Host.SetSpeed(100);
            });
        if (Is(lower, "customspeed="))
        {
            int v = ParseNumber(Param(command));
            return new Simple((m, s) =>
            {
                s.Host.SetTurbo(false);
                s.Host.SetSpeed(v);
            });
        }
        if (Is(lower, "creatediskdata="))
        {
            string f = Param(command);
            return new Simple((m, s) =>
            {
                string path = s.Host.ResolvePath(f);
                File.WriteAllBytes(path, Core.Disk.BlankDisk.Create(Core.Disk.BlankDiskFormat.Data));
                s.Host.InsertDisk(m, DiskDrive.A, path);
            });
        }
        return null;
    }

    static (string Value, string Label) SplitComma(string p)
    {
        int c = p.IndexOf(',');
        return c < 0 ? (p, null) : (p[..c].Trim(), p[(c + 1)..].Trim());
    }

    static bool OnOff(string s) => s.Trim().ToLowerInvariant() switch { "on" => true, "off" => false, var x => ParseNumber(x) != 0 };

    /// <summary>USERMANUAL_TO_CPC_KBD: key number of the user manual (line * 8 + bit) -> matrix code.</summary>
    public static int Matrix(int key) => ((key >> 3) << 4) | (key & 7);

    // ------------------------------------------------------------------ running
    public void Start()
    {
        _index = 0;
        _started = false;
        Running = _actions.Count > 0;
        if (!Running)
            Finished?.Invoke(Lang.T("CheatScript.ScriptContainsNoCommand"));
    }

    public void Stop(string message = null)
    {
        message ??= Lang.T("CheatScript.ScriptStopped");
        if (!Running)
            return;
        Running = false;
        Finished?.Invoke(message);
    }

    /// <summary>One frame of the CPC (TFormCheatScripts::OnCPCEvent), on the emulation thread.</summary>
    public void Tick(CpcMachine m)
    {
        if (!Running)
            return;
        Action action = _actions[_index];
        if (!_started)
        {
            _started = true;
            Safe(m, () => action.Start(m, this));
        }
        int guard = 0;
        while (action != null && Running)
        {
            if (!Safe(m, () => action.Execute(m, this)))
                return;
            if (!action.IsFinished)
                return;
            int next = _index + 1;
            string label = action.Next;
            if (!string.IsNullOrEmpty(label))
            {
                int target = _actions.FindIndex(a => a.Label != null && a.Label.Equals(label, StringComparison.OrdinalIgnoreCase));
                if (target < 0)
                {
                    Stop(Lang.F("CheatScript.LineLabelDoesNotExistScriptStopped", action.Line, label));
                    return;
                }
                next = target;
            }
            if (action.Terminates || next >= _actions.Count)
            {
                Running = false;
                Finished?.Invoke(action is ExitAction ? Lang.T("CheatScript.ScriptFinishedExit") : Lang.T("CheatScript.ScriptFinished"));
                return;
            }
            _index = next;
            action = _actions[_index];
            if (!Safe(m, () => action.Start(m, this)))
                return;
            // a loop without waiting goes on at the next frame
            if (++guard > 10000)
                return;
        }
    }

    bool Safe(CpcMachine m, System.Action body)
    {
        try
        {
            body();
            return true;
        }
        catch (Exception ex)
        {
            int line = _index < _actions.Count ? _actions[_index].Line : 0;
            Stop(Lang.F("CheatScript.LineScriptStopped", line, ex.Message));
            return false;
        }
    }

    // ------------------------------------------------------------------ commands
    sealed class Nothing : Action
    {
    }

    sealed class Simple : Action
    {
        readonly Action<CpcMachine, CheatScript> _body;
        public Simple(Action<CpcMachine, CheatScript> body) => _body = body;
        public override void Execute(CpcMachine m, CheatScript s) => _body(m, s);
    }

    sealed class End : Action
    {
        public override bool Terminates => true;
    }

    /// <summary>goto label: the script goes on at the label.</summary>
    sealed class Goto : Action
    {
        readonly string _label;
        public Goto(string label) => _label = label;
        public override string Next => _label;
    }

    class ExitAction : Action
    {
    }

    sealed class Exit : ExitAction
    {
        readonly int _code;
        public Exit(int code) => _code = code;
        public override void Execute(CpcMachine m, CheatScript s) => s.Host.Exit(_code);
        public override bool Terminates => true;
    }

    sealed class NoScreenshotAction : Action
    {
        public override void Execute(CpcMachine m, CheatScript s) => s.NoScreenshot = true;
    }

    /// <summary>wait=ms (TCheatActionWait: one tick per frame of 20 ms).</summary>
    sealed class Wait : Action
    {
        readonly int _frames;
        int _counter;
        public Wait(int ms)
        {
            if (ms < 0)
                throw new ArgumentException();
            _frames = (ms + 10) / 20;
        }
        public override void Start(CpcMachine m, CheatScript s) => _counter = _frames;
        public override void Execute(CpcMachine m, CheatScript s)
        {
            if (_counter > 0)
                _counter--;
        }
        public override bool IsFinished => _counter == 0;
    }

    sealed class KeyDown : Action
    {
        readonly int _key;
        public KeyDown(int key)
        {
            if (key < 0 || key >= 128)
                throw new ArgumentException();
            _key = key;
        }
        public override void Execute(CpcMachine m, CheatScript s) => m.PressMatrixKey((ushort)Matrix(_key));
    }

    sealed class KeyUp : Action
    {
        readonly int _key;              // -1: all
        public KeyUp(int key)
        {
            if (key >= 128)
                throw new ArgumentException();
            _key = key;
        }
        public override void Execute(CpcMachine m, CheatScript s)
        {
            if (_key < 0)
                m.ReleaseAllMatrixKeys();
            else
                m.ReleaseMatrixKey((ushort)Matrix(_key));
        }
    }

    /// <summary>autotype= / autotypeandwait= (the text up to the end of the line; \n = RETURN).</summary>
    sealed class AutoType : Action
    {
        readonly string _text;
        readonly bool _wait;
        CpcMachine _m;
        public AutoType(string text, bool wait)
        {
            _text = text.Replace("\\n", "\n");
            _wait = wait;
        }
        public override void Start(CpcMachine m, CheatScript s)
        {
            _m = m;
            m.AutoType(_text);
        }
        public override bool IsFinished => !_wait || _m == null || !_m.IsAutoTyping;
    }

    sealed class Poke : Action
    {
        readonly int _address, _value;
        public Poke(int address, int value)
        {
            if (address < 0 || address > 0xFFFF || value < 0 || value > 0xFF)
                throw new ArgumentException();
            _address = address;
            _value = value;
        }
        public override void Execute(CpcMachine m, CheatScript s) => m.PokeZ80((ushort)_address, (byte)_value);
    }

    /// <summary>diff= / equal=: a byte of the RAM (with a mask) compared to a value; branch if different / equal.</summary>
    sealed class Compare : Action
    {
        readonly int _address, _value, _mask;
        readonly string _label;
        readonly bool _equal;
        bool _branch;
        public Compare(int address, int value, int mask, string label, bool equal)
        {
            if (address < 0 || address > 0xFFFF || value < 0 || value > 0xFF || mask < 0 || mask > 0xFF)
                throw new ArgumentException();
            _address = address;
            _value = value;
            _mask = mask;
            _label = label;
            _equal = equal;
        }
        public override void Start(CpcMachine m, CheatScript s) => _branch = false;
        public override void Execute(CpcMachine m, CheatScript s) => _branch = ((m.PeekRam(_address) & _mask) == _value) == _equal;
        public override string Next => _branch ? _label : null;
    }

    /// <summary>drivemotor= / tapemotor=: branch when the motor is in the state given (on / off).</summary>
    sealed class Test : Action
    {
        readonly string _label;
        readonly bool _expected;
        readonly Func<CpcMachine, bool> _state;
        bool _branch;
        public Test(string label, bool expected, Func<CpcMachine, bool> state)
        {
            if (string.IsNullOrEmpty(label))
                throw new ArgumentException();
            _label = label;
            _expected = expected;
            _state = state;
        }
        public override void Start(CpcMachine m, CheatScript s) => _branch = false;
        public override void Execute(CpcMachine m, CheatScript s) => _branch = _state(m) == _expected;
        public override string Next => _branch ? _label : null;
    }

    /// <summary>Branch when the condition holds (pressedkeyscount=, cpckeypressed=, keyshiftpressed=...).</summary>
    sealed class Branch : Action
    {
        readonly string _label;
        readonly Func<CpcMachine, bool> _condition;
        bool _branch;
        public Branch(string label, Func<CpcMachine, bool> condition)
        {
            if (string.IsNullOrEmpty(label))
                throw new ArgumentException();
            _label = label;
            _condition = condition;
        }
        public override void Start(CpcMachine m, CheatScript s) => _branch = false;
        public override void Execute(CpcMachine m, CheatScript s) => _branch = _condition(m);
        public override string Next => _branch ? _label : null;
    }

    /// <summary>pause: the emulator is paused, the script waits until it runs again.</summary>
    sealed class Pause : Action
    {
        IScriptHost _host;
        public override void Start(CpcMachine m, CheatScript s)
        {
            _host = s.Host;
            s.Host.SetPaused(true);
        }
        public override bool IsFinished => _host == null || !_host.IsPaused;
    }

    sealed class Screenshot : Action
    {
        readonly string _file;
        readonly bool _mode2;
        public Screenshot(string file, bool mode2)
        {
            if (file.Length == 0)
                throw new ArgumentException();
            _file = file;
            _mode2 = mode2;
        }
        public override void Execute(CpcMachine m, CheatScript s)
        {
            if (s.NoScreenshot)
                return;
            ScriptScreen.Save(m, s.Host.ResolvePath(_file), _mode2);
        }
    }

    sealed class ScreenDiff : Action
    {
        readonly string _file, _label;
        readonly bool _mode2;
        bool _branch;
        public ScreenDiff(string file, string label, bool mode2)
        {
            if (string.IsNullOrEmpty(file) || string.IsNullOrEmpty(label))
                throw new ArgumentException();
            _file = file;
            _label = label;
            _mode2 = mode2;
        }
        public override void Start(CpcMachine m, CheatScript s) => _branch = false;
        public override void Execute(CpcMachine m, CheatScript s) => _branch = !ScriptScreen.Equals(m, s.Host.ResolvePath(_file), _mode2);
        public override string Next => _branch ? _label : null;
    }

    /// <summary>copyfile=name: an AMSDOS file of the disk in A copied on the disk in B.</summary>
    sealed class CopyFile : Action
    {
        readonly string _name;
        public CopyFile(string name)
        {
            if (name.Length == 0)
                throw new ArgumentException();
            _name = name.ToUpperInvariant();
        }
        public override void Execute(CpcMachine m, CheatScript s)
        {
            AmsdosFileSystem a = m.OpenFileSystem(DiskDrive.A) ?? throw new IOException(Lang.T("CheatScript.NoAMSDOSDiskDrive"));
            AmsdosFileSystem b = m.OpenFileSystem(DiskDrive.B) ?? throw new IOException(Lang.T("CheatScript.NoAMSDOSDiskDriveB"));
            AmsdosFile file = a.Files.FirstOrDefault(f => f.FullName == _name || f.Name == _name)
                ?? throw new IOException(Lang.F("CheatScript.FileNotDiskDrive", _name));
            b.Write(file.User, file.Name, file.Extension, a.ReadFile(file, keepHeader: true), file.ReadOnly, file.Hidden);
        }
    }

    /// <summary>tape2wav= / tape2csw= / tape2ppi=: the tape inserted converted, next to the original file.</summary>
    sealed class TapeConvert : Action
    {
        readonly string _name;
        readonly Func<byte[], byte[]> _convert;
        public TapeConvert(string name, Func<byte[], byte[]> convert)
        {
            if (name.Length == 0)
                throw new ArgumentException();
            _name = name;
            _convert = convert;
        }
        public override void Execute(CpcMachine m, CheatScript s)
        {
            byte[] samples = m.GetTapeSamples() ?? throw new IOException(Lang.T("CheatScript.NoTapeInserted"));
            File.WriteAllBytes(s.Host.ResolvePath(_name), _convert(samples));
        }
    }
}
