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
        _alc = alc; _al = al; _device = device; _context = context; _frequency = frequency;
        _source = _al.GenSource();
        for (int i = 0; i < BufferCount; i++) { _buffers[i] = _al.GenBuffer(); _free.Enqueue(_buffers[i]); }
    }

    /// <summary>Opens the default audio device; returns null when no audio is available.</summary>
    public static OpenALAudioOutput TryCreate(int frequency)
    {
        try
        {
            var alc = ALContext.GetApi(true);
            var al = AL.GetApi(true);
            Device* device = alc.OpenDevice("");
            if (device == null) return null;
            Context* context = alc.CreateContext(device, null);
            if (context == null) { alc.CloseDevice(device); return null; }
            alc.MakeContextCurrent(context);
            return new OpenALAudioOutput(alc, al, device, context, frequency);
        }
        catch (Exception)
        {
            return null;
        }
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
        set { _volume = Math.Clamp(value, 0f, 1f); _al.SetSourceProperty(_source, SourceFloat.Gain, _volume); }
    }

    void Reclaim()
    {
        // A stopped source reports all its buffers as processed: only reclaim while playing
        _al.GetSourceProperty(_source, GetSourceInteger.SourceState, out int state);
        if ((SourceState)state != SourceState.Playing) return;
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
        if (_disposed) return false;
        Reclaim();
        if (_free.Count == 0) return false;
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
        foreach (uint b in _buffers) _free.Enqueue(b);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Stop();
        _al.DeleteSource(_source);
        foreach (var b in _buffers) _al.DeleteBuffer(b);
        _alc.MakeContextCurrent(null);
        _alc.DestroyContext(_context);
        _alc.CloseDevice(_device);
        _al.Dispose();
        _alc.Dispose();
    }
}
