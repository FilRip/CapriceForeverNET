// Audio output of iOS (an audio queue of AudioToolbox), in place of OpenALAudioOutput of the PC (same members:
// the emulation keeps 2 to 4 frames of sound in advance, Emulation/EmulatorRunner.cs).
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using AudioToolbox;
using AVFoundation;
using Foundation;

namespace CapriceForever.Desktop.Audio;

public sealed unsafe class IOSAudioOutput : IDisposable
{
    /// <summary>Size of a buffer of the queue: one frame of the CPC (20 ms: 3.5 Kb at 44.1 kHz) and more.</summary>
    const int BufferBytes = 16384;
    const int PoolSize = 12;

    readonly OutputAudioQueue _queue;
    readonly object _lock = new();
    readonly Stack<IntPtr> _free = new();        // buffers ready to be filled
    readonly HashSet<IntPtr> _queued = [];     // buffers given to the queue, not played yet
    NSObject _interruptions;
    bool _running;
    bool _disposed;
    float _volume = 1f;

    public const int BufferCount = 8;

    IOSAudioOutput(OutputAudioQueue queue)
    {
        _queue = queue;
        _queue.BufferCompleted += OnBufferCompleted;
        // a call, an alarm...: iOS stops the queue; after it, the session is active again and the next block
        // starts the queue again
        _interruptions = AVAudioSession.Notifications.ObserveInterruption((_, e) =>
        {
            if (e.InterruptionType == AVAudioSessionInterruptionType.Began)
                Stop();
            else
                AVAudioSession.SharedInstance().SetActive(true, out NSError _);
        });
    }

    public static IOSAudioOutput TryCreate(int frequency, string deviceName = null)
    {
        try
        {
            // the sound of a game: heard even with the silent switch on, with the music of other applications
            AVAudioSession session = AVAudioSession.SharedInstance();
            session.SetCategory(AVAudioSessionCategory.Playback, AVAudioSessionCategoryOptions.MixWithOthers, out NSError _);
            session.SetActive(true, out NSError _);

            AudioStreamBasicDescription format = AudioStreamBasicDescription.CreateLinearPCM(frequency, 2, 16, false);
            OutputAudioQueue queue = new(format);
            IOSAudioOutput output = new(queue);
            for (int i = 0; i < PoolSize; i++)
            {
                if (queue.AllocateBuffer(BufferBytes, out IntPtr buffer) != AudioQueueStatus.Ok)
                {
                    output.Dispose();
                    return null;
                }
                output._free.Push(buffer);
            }
            return output;
        }
        catch (Exception)
        {
            return null;
        }
    }

    public string DeviceName => "iOS";

    /// <summary>No choice of the output on iOS (Son > Mixage): the system chooses.</summary>
    public static (List<string> Devices, string Default) ListDevices() => ([], null);

    void OnBufferCompleted(object sender, BufferCompletedEventArgs e)
    {
        lock (_lock)
        {
            // (a buffer given back after Stop is already free)
            if (_queued.Remove(e.IntPtrBuffer))
                _free.Push(e.IntPtrBuffer);
        }
    }

    /// <summary>Number of blocks (frames of the CPC) waiting to be played.</summary>
    public int Queued
    {
        get
        {
            lock (_lock)
                return _disposed ? 0 : _queued.Count;
        }
    }

    public float Volume
    {
        get => _volume;
        set
        {
            _volume = Math.Clamp(value, 0f, 1f);
            if (!_disposed)
                _queue.Volume = _volume;
        }
    }

    public bool IsPlaying => !_disposed && _running;

    /// <summary>Queues 16 bits stereo samples.</summary>
    public bool Submit(ReadOnlySpan<short> samples)
    {
        lock (_lock)
        {
            if (_disposed || samples.Length < 2)
                return false;
            ReadOnlySpan<byte> bytes = MemoryMarshal.AsBytes(samples);
            int done = 0;
            while (done < bytes.Length)
            {
                // all the buffers in the queue: the rest is lost (the emulation waits before, at 4 blocks)
                if (_free.Count == 0)
                    break;
                int n = Math.Min(BufferBytes, bytes.Length - done) & ~3;
                if (n <= 0)
                    break;
                IntPtr buffer = _free.Pop();
                AudioQueueBuffer* b = (AudioQueueBuffer*)buffer;
                bytes.Slice(done, n).CopyTo(new Span<byte>((void*)b->AudioData, n));
                b->AudioDataByteSize = (uint)n;
                if (_queue.EnqueueBuffer(buffer, n, null) != AudioQueueStatus.Ok)
                {
                    _free.Push(buffer);
                    break;
                }
                _queued.Add(buffer);
                done += n;
            }
            if (!_running && _queued.Count > 0)
                _running = _queue.Start() == AudioQueueStatus.Ok;
            return done > 0;
        }
    }

    /// <summary>Stops the sound and forgets what was waiting.</summary>
    public void Stop()
    {
        lock (_lock)
        {
            if (_disposed)
                return;
            _running = false;
        }
        // (outside the lock: the queue can give its buffers back while it stops)
        _queue.Stop(true);
        lock (_lock)
        {
            foreach (nint buffer in _queued)
                _free.Push(buffer);
            _queued.Clear();
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed)
                return;
            _disposed = true;
            _running = false;
        }
        try
        {
            _queue.Stop(true);
        }
        catch (Exception)
        {
        }
        _interruptions?.Dispose();
        _interruptions = null;
        _queue.Dispose();
    }
}
