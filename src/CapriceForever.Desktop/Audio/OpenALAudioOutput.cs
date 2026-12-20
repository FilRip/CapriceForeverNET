// Audio output through OpenAL Soft (Windows, Linux, macOS).
// Replaces Windows/TAudioContext.cpp (OpenAL as well in the original).
using System;
using System.Collections.Generic;
using Silk.NET.OpenAL;

namespace CapriceForever.Desktop.Audio;

public sealed unsafe class OpenALAudioOutput : IDisposable
{
    readonly ALContext _alc;
    readonly AL _al;
    readonly Device* _device;
    readonly Context* _context;
    readonly uint _source;
    readonly uint[] _buffers = new uint[BufferCount];
    // Buffers handed to the source, in queue order. The bookkeeping uses our own ids only: the values
    // returned by alSourceUnqueueBuffers are not trusted (in some source states they can be wrong).
    readonly Queue<uint> _queued = new();
    readonly Queue<uint> _free = new();
    readonly int _frequency;
    bool _disposed;

    public const int BufferCount = 8;

    OpenALAudioOutput(ALContext alc, AL al, Device* device, Context* context, int frequency)
    {
        _alc = alc;
        _al = al;
        _device = device;
        _context = context;
        _frequency = frequency;
        _source = _al.GenSource();
        for (int i = 0; i < BufferCount; i++)
        {
            _buffers[i] = _al.GenBuffer();
            _free.Enqueue(_buffers[i]);
        }
    }

    /// <summary>
    /// Opens the audio device named <paramref name="deviceName"/> (a name given by <see cref="ListDevices"/>), the default
    /// device of the system when null or not found; returns null when no audio is available.
    /// </summary>
    public static OpenALAudioOutput TryCreate(int frequency, string deviceName = null)
    {
        try
        {
            ALContext alc = ALContext.GetApi(true);
            AL al = AL.GetApi(true);
            Device* device = null;
            if (!string.IsNullOrEmpty(deviceName))
                device = alc.OpenDevice(deviceName);
            if (device == null)
                device = alc.OpenDevice("");
            if (device == null)
                return null;
            Context* context = alc.CreateContext(device, null);
            if (context == null)
            {
                alc.CloseDevice(device);
                return null;
            }
            alc.MakeContextCurrent(context);
            OpenALAudioOutput output = new(alc, al, device, context, frequency);
            string name = GetString(alc, device, AllDevicesSpecifier);
            output.DeviceName = string.IsNullOrEmpty(name) ? GetString(alc, device, DeviceSpecifier) : name;
            return output;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Name of the open device.</summary>
    public string DeviceName { get; private set; }

    // ALC_ENUMERATE_ALL_EXT (OpenAL Soft): every output, with its full name
    const int DefaultAllDevicesSpecifier = 0x1012, AllDevicesSpecifier = 0x1013;
    const int DefaultDeviceSpecifier = 0x1004, DeviceSpecifier = 0x1005;

    /// <summary>
    /// The audio outputs of the system and the default one (alcGetString, ALC_ALL_DEVICES_SPECIFIER). Empty when
    /// OpenAL is missing.
    /// </summary>
    public static (List<string> Devices, string Default) ListDevices()
    {
        List<string> list = [];
        string def = null;
        try
        {
            ALContext alc = ALContext.GetApi(true);
            delegate* unmanaged[Cdecl]<Device*, int, byte*> getString = (delegate* unmanaged[Cdecl]<Device*, int, byte*>)alc.Context.GetProcAddress("alcGetString");
            if (getString == null)
                return (list, null);
            byte* p = getString(null, AllDevicesSpecifier);
            int defKey = DefaultAllDevicesSpecifier;
            if (p == null || *p == 0)
            {
                p = getString(null, DeviceSpecifier);
                defKey = DefaultDeviceSpecifier;
            }
            // a list of strings ended by two zeros
            while (p != null && *p != 0)
            {
                int n = 0;
                while (p[n] != 0)
                    n++;
                list.Add(System.Text.Encoding.UTF8.GetString(p, n));
                p += n + 1;
            }
            byte* d = getString(null, defKey);
            if (d != null)
                def = System.Runtime.InteropServices.Marshal.PtrToStringUTF8((IntPtr)d);
        }
        catch (Exception)
        {
        }
        return (list, def);
    }

    static string GetString(ALContext alc, Device* device, int key)
    {
        delegate* unmanaged[Cdecl]<Device*, int, byte*> getString = (delegate* unmanaged[Cdecl]<Device*, int, byte*>)alc.Context.GetProcAddress("alcGetString");
        if (getString == null)
            return null;
        byte* p = getString(device, key);
        return p == null ? null : System.Runtime.InteropServices.Marshal.PtrToStringUTF8((IntPtr)p);
    }

    /// <summary>Number of buffers waiting to be played.</summary>
    public int Queued
    {
        get
        {
            Reclaim();
            return _queued.Count;
        }
    }

    float _volume = 1f;
    public float Volume
    {
        get => _volume;
        set
        {
            _volume = Math.Clamp(value, 0f, 1f);
            _al.SetSourceProperty(_source, SourceFloat.Gain, _volume);
        }
    }

    void Reclaim()
    {
        // A stopped source reports all its buffers as processed: only reclaim while playing
        _al.GetSourceProperty(_source, GetSourceInteger.SourceState, out int state);
        if ((SourceState)state != SourceState.Playing)
            return;
        _al.GetSourceProperty(_source, GetSourceInteger.BuffersProcessed, out int processed);
        processed = Math.Min(processed, _queued.Count);
        while (processed-- > 0)
        {
            uint b = 0;
            _al.SourceUnqueueBuffers(_source, 1, &b);
            _free.Enqueue(_queued.Dequeue());
        }
    }

    /// <summary>Queues 16 bits stereo samples. Returns false when every buffer is in use.</summary>
    /// <summary>True while the source is playing.</summary>
    public bool IsPlaying
    {
        get
        {
            _al.GetSourceProperty(_source, GetSourceInteger.SourceState, out int state);
            return (SourceState)state == SourceState.Playing;
        }
    }

    public bool Submit(ReadOnlySpan<short> samples)
    {
        if (_disposed)
            return false;
        Reclaim();
        if (_free.Count == 0)
            return false;
        uint b = _free.Dequeue();
        fixed (short* p = samples)
            _al.BufferData(b, BufferFormat.Stereo16, p, samples.Length * 2, _frequency);
        _al.SourceQueueBuffers(_source, 1, &b);
        _queued.Enqueue(b);
        _al.GetSourceProperty(_source, GetSourceInteger.SourceState, out int state);
        if ((SourceState)state != SourceState.Playing && Queued >= 2)
            _al.SourcePlay(_source);
        return true;
    }

    /// <summary>Stops the sound and gives all the buffers back (the source returns to its initial state).</summary>
    public void Stop()
    {
        _al.SourceStop(_source);
        // back to the initial state (a stopped source would report new buffers as already played)
        _al.SourceRewind(_source);
        // detaching the buffer releases the whole queue of a stopped/initial source
        _al.SetSourceProperty(_source, SourceInteger.Buffer, 0);
        _queued.Clear();
        _free.Clear();
        foreach (uint b in _buffers)
            _free.Enqueue(b);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        Stop();
        _al.DeleteSource(_source);
        foreach (uint b in _buffers)
            _al.DeleteBuffer(b);
        _alc.MakeContextCurrent(null);
        _alc.DestroyContext(_context);
        _alc.CloseDevice(_device);
        _al.Dispose();
        _alc.Dispose();
    }
}
