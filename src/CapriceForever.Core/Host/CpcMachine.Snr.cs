// CapriceForever.Core - SNR sessions ("CPC Sessions" of Caprice Forever): a snapshot, then the keyboard / joystick
// actions frame by frame, to play a game session again exactly.
//
// Format (as read by TEmulator::PlaySNRSession / PlaySNRStream of the original):
//   snapshot version 3 with the id "RW - SNR" (header + RAM + chunks), optional "DSCA"/"DSCB" chunks (disk file
//   names), "SNRV" chunk (1 byte: version), then "SNR " followed (without size) by the keyboard matrix (10 bytes),
//   the clock (64 bytes in version 1), the total of cycles (8 bytes) and the stream up to the end of the file:
//     count of frames (1 byte 1-255, or 0 + 16 bits) before the next actions,
//     actions size (bit 7 = synchronisation, 4 bytes follow; 0 = nothing; 0x7F = the last actions again),
//     actions: a byte < 0x80 toggles a key of the matrix (line * 8 + bit); mouse and clock actions are skipped.
using System;
using System.Collections.Generic;
using System.Text;

namespace CapriceForever.Core.Host;

public unsafe partial class CpcMachine
{
    // ------------------------------------------------------------------ recording
    List<byte> _snrStream;
    byte[] _snrSnapshot;
    readonly byte[] _snrStartKeys = new byte[10];
    readonly byte[] _snrLastKeys = new byte[10];
    long _snrFrames, _snrLastBlock;

    public bool IsRecordingSnr => _snrStream != null;

    /// <summary>Frames recorded (or played).</summary>
    public long SnrFrames => _snrStream != null || _snr2W != null ? _snrFrames : _snrPlayedFrames;

    /// <summary>Starts recording a session: snapshot of now, then every change of the keyboard matrix.</summary>
    public void StartSnrRecording()
    {
        StopSnrPlayback();
        StopSnr2Playback();
        _snr2W = null; _snr2Events = null;
        _snrSnapshot = SaveSnapshot();
        for (int i = 0; i < 10; i++) _snrStartKeys[i] = _snrLastKeys[i] = NativeCPC->keyboard_matrix[i];
        _snrStream = new List<byte>(1 << 16);
        _snrFrames = _snrLastBlock = 0;
    }

    /// <summary>Called at the start of each frame: the keys changed since the previous frame are noted.</summary>
    void RecordSnrFrame()
    {
        if (_snrStream == null) return;
        byte* m = NativeCPC->keyboard_matrix;
        var toggles = new List<byte>();
        for (int line = 0; line < 10; line++)
        {
            int diff = m[line] ^ _snrLastKeys[line];
            for (int bit = 0; bit < 8; bit++)
                if ((diff & (1 << bit)) != 0) toggles.Add((byte)(line << 3 | bit));
            _snrLastKeys[line] = m[line];
        }
        if (toggles.Count == 0) return;
        if (_snrFrames == 0)
        {
            // before the first frame: part of the starting keyboard
            for (int i = 0; i < 10; i++) _snrStartKeys[i] = m[i];
            return;
        }
        WriteSnrDelay(_snrFrames - _snrLastBlock);
        _snrStream.Add((byte)toggles.Count);
        _snrStream.AddRange(toggles);
        _snrLastBlock = _snrFrames;
    }

    /// <summary>Number of frames before the next actions (blocks without actions beyond 65535 frames).</summary>
    void WriteSnrDelay(long frames)
    {
        while (frames > 65535)
        {
            WriteSnrCount(65535);
            _snrStream.Add(0);          // no action
            frames -= 65535;
        }
        WriteSnrCount((int)Math.Max(1, frames));
    }

    void WriteSnrCount(int count)
    {
        if (count < 256) _snrStream.Add((byte)count);
        else { _snrStream.Add(0); _snrStream.Add((byte)count); _snrStream.Add((byte)(count >> 8)); }
    }

    /// <summary>
    /// Ends the recording and gives the .snr file. <paramref name="diskA"/> / <paramref name="diskB"/>: names of the
    /// disk files in the drives (looked for next to the .snr file when it is played), or null.
    /// </summary>
    public byte[] StopSnrRecording(string diskA, string diskB)
    {
        if (_snrStream == null) return null;
        // up to now, then the end
        WriteSnrDelay(_snrFrames - _snrLastBlock);
        _snrStream.Add(0);
        _snrStream.Add(1);
        var file = new List<byte>(_snrSnapshot.Length + _snrStream.Count + 256);
        Encoding.ASCII.GetBytes("RW - SNR").CopyTo(_snrSnapshot, 0);
        file.AddRange(_snrSnapshot);
        void Chunk(string id, byte[] data)
        {
            file.AddRange(Encoding.ASCII.GetBytes(id));
            file.AddRange(BitConverter.GetBytes((uint)data.Length));
            file.AddRange(data);
        }
        if (!string.IsNullOrEmpty(diskA)) Chunk("DSCA", Encoding.UTF8.GetBytes(diskA));
        if (!string.IsNullOrEmpty(diskB)) Chunk("DSCB", Encoding.UTF8.GetBytes(diskB));
        Chunk("SNRV", new byte[] { 1 });
        file.AddRange(Encoding.ASCII.GetBytes("SNR "));
        file.AddRange(_snrStartKeys);
        file.AddRange(new byte[64]);       // clock (not used)
        file.AddRange(new byte[8]);        // total of cycles (not used)
        file.AddRange(_snrStream);
        _snrStream = null;
        _snrSnapshot = null;
        return file.ToArray();
    }

    // ------------------------------------------------------------------ playing
    byte[] _snrPlay;
    int _snrPos, _snrActionPos, _snrActionSize, _snrCount;
    long _snrPlayedFrames;

    public bool IsPlayingSnr => _snrPlay != null;

    /// <summary>Raised (emulation thread) when the end of the session is reached.</summary>
    public event Action SnrPlaybackEnded;

    /// <summary>Contents of a .snr file, split: snapshot (as a .sna), disk names, start of the stream.</summary>
    public sealed class SnrFile
    {
        public byte[] Snapshot;
        public string DiskA, DiskB;
        public byte[] Data;
        public int StreamStart, KeysStart;

        public static SnrFile Read(byte[] f)
        {
            if (f.Length < 0x100 || Encoding.ASCII.GetString(f, 0, 8) != "RW - SNR")
                throw new System.IO.InvalidDataException("Ce fichier n'est pas une session CPC (.snr).");
            if (f[0x10] < 3) throw new System.IO.InvalidDataException("Session .snr d'une version non prise en charge.");
            var r = new SnrFile { Data = f };
            int ramKB = (f[0x6B] + f[0x6C] * 256) & ~0x3F;
            int p = 0x100 + ramKB * 1024;
            var snapshot = new List<byte>(f.AsSpan(0, Math.Min(p, f.Length)).ToArray());
            int version = 0;
            while (p + 4 <= f.Length)
            {
                string id = Encoding.ASCII.GetString(f, p, 4);
                if (id == "SNR ")
                {
                    r.KeysStart = p + 4;
                    r.StreamStart = p + 4 + 10 + (version == 0 ? 51 : 64) + 8;
                    break;
                }
                if (p + 8 > f.Length) break;
                int size = (int)BitConverter.ToUInt32(f, p + 4);
                if (size < 0 || p + 8 + size > f.Length) break;
                if (id == "DSCA") r.DiskA = Encoding.UTF8.GetString(f, p + 8, size).TrimEnd('\0');
                else if (id == "DSCB") r.DiskB = Encoding.UTF8.GetString(f, p + 8, size).TrimEnd('\0');
                else if (id == "SNRV") version = size > 0 ? f[p + 8] : 0;
                else snapshot.AddRange(f.AsSpan(p, 8 + size).ToArray());       // MEM, CPC+... : part of the snapshot
                p += 8 + size;
            }
            if (r.StreamStart == 0 || r.StreamStart > f.Length) throw new System.IO.InvalidDataException("Session .snr sans données de jeu.");
            if (version > 1) throw new System.IO.InvalidDataException($"Session .snr de version {version} non prise en charge.");
            var sna = snapshot.ToArray();
            Encoding.ASCII.GetBytes("MV - SNA").CopyTo(sna, 0);
            r.Snapshot = sna;
            return r;
        }
    }

    /// <summary>Starts playing the session (its snapshot must have been loaded just before).</summary>
    public void StartSnrPlayback(SnrFile snr)
    {
        StopSnrRecordingSilently();
        StopSnr2Playback();
        _snr2W = null; _snr2Events = null;
        _snrPlay = snr.Data;
        for (int i = 0; i < 10; i++) NativeCPC->keyboard_matrix[i] = snr.Data[snr.KeysStart + i];
        _snrPos = snr.StreamStart;
        _snrActionPos = _snrActionSize = 0;
        _snrPlayedFrames = 0;
        _snrCount = ReadSnrCount();
        if (_snrPos >= _snrPlay.Length) StopSnrPlayback();
    }

    void StopSnrRecordingSilently() { _snrStream = null; _snrSnapshot = null; }

    int ReadSnrCount()
    {
        if (_snrPos >= _snrPlay.Length) return 1;
        if (_snrPlay[_snrPos] == 0)
        {
            int c = _snrPos + 2 < _snrPlay.Length ? _snrPlay[_snrPos + 1] | _snrPlay[_snrPos + 2] << 8 : 1;
            _snrPos += 3;
            return c == 0 ? 65536 : c;
        }
        return _snrPlay[_snrPos++];
    }

    /// <summary>End of each frame (PlaySNRStream of the original).</summary>
    void TickSnr()
    {
        if (_snrStream != null) { _snrFrames++; return; }
        if (_snrPlay == null) return;
        _snrPlayedFrames++;
        if (--_snrCount > 0) return;
        if (_snrPos >= _snrPlay.Length) { StopSnrPlayback(); SnrPlaybackEnded?.Invoke(); return; }
        int size = _snrPlay[_snrPos++];
        if ((size & 0x80) != 0) { size &= 0x7F; _snrPos += 4; }       // synchronisation
        if (size != 0)
        {
            if (size < 0x7F)
            {
                _snrActionPos = _snrPos;
                _snrActionSize = size;
                _snrPos += size;
            }
            int a = _snrActionPos, end = Math.Min(_snrActionPos + _snrActionSize, _snrPlay.Length);
            byte* matrix = NativeCPC->keyboard_matrix;
            while (a < end)
            {
                byte action = _snrPlay[a];
                if ((action & 0xE0) == 0xE0) a += (action & 0x1F) + 1;          // clock
                else if ((action & 0x80) != 0)
                {
                    // mouse (not emulated here): skipped
                    a++;
                    if ((action & 0x01) != 0) a++;
                    if ((action & 0x60) != 0) { a++; if ((action & 0x40) != 0) a++; }
                    if ((action & 0x18) != 0) { a++; if ((action & 0x10) != 0) a++; }
                    if ((action & 0x06) != 0) { a++; if ((action & 0x04) != 0) a++; }
                }
                else
                {
                    if (action >> 3 < 10) matrix[action >> 3] ^= (byte)(1 << (action & 7));
                    a++;
                }
            }
        }
        _snrCount = ReadSnrCount();
        if (_snrPos >= _snrPlay.Length) { StopSnrPlayback(); SnrPlaybackEnded?.Invoke(); }
    }

    /// <summary>Stops the playing (all the keys released, as in the original).</summary>
    public void StopSnrPlayback()
    {
        if (_snrPlay == null) return;
        _snrPlay = null;
        for (int i = 0; i < 10; i++) NativeCPC->keyboard_matrix[i] = 0xFF;
    }
}
