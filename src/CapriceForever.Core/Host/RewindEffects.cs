// Effects of the rewind (CpcMachine.Rewind.cs): the image crossed by bands of interference, as a video tape played
// backwards, and the sound of a tape rewinding (motor, tape that whistles, hiss), higher when it goes faster.
using System;

namespace CapriceForever.Core.Host;

public sealed unsafe partial class CpcMachine
{
    /// <summary>Bands of interference on the image (screen buffer), moving from one call to the next.</summary>
    public void DrawRewindNoise(int tick)
    {
        uint* screen = _screen;
        if (screen == null)
            return;
        int w = ScreenWidth, h = VisibleHeight;
        Random rnd = new(tick * 7919 + 17);
        uint* line = stackalloc uint[w];
        // 2 or 3 bands that go down the screen, each at its speed
        for (int b = 0; b < 3; b++)
        {
            int height = 8 + (b * 5 + tick) % 11;
            int y0 = (tick * (3 + b * 2) + b * 97) % (h + height) - height;
            if (b == 2 && (tick / 25) % 2 == 0)
                continue;
            for (int y = Math.Max(0, y0); y < Math.Min(h, y0 + height); y++)
            {
                uint* row = screen + (VisibleY + y) * w;
                // the line moved sideways, mixed with noise (stronger in the middle of the band)
                int shift = rnd.Next(-10, 11);
                for (int x = 0; x < w; x++)
                    line[x] = row[Math.Clamp(x - shift, 0, w - 1)];
                double middle = 1 - Math.Abs((y - y0) * 2.0 / height - 1);
                int strength = (int)(90 + 140 * middle);
                for (int x = 0; x < w; x++)
                {
                    uint p = line[x];
                    int noise = rnd.Next(256);
                    int r = (int)((p >> 16) & 0xFF), g = (int)((p >> 8) & 0xFF), bl = (int)(p & 0xFF);
                    r += (noise - r) * strength / 256;
                    g += (noise - g) * strength / 256;
                    bl += (noise - bl) * strength / 256;
                    row[x] = 0xFF000000u | (uint)(r << 16) | (uint)(g << 8) | (uint)bl;
                }
            }
        }
        // a few white dots everywhere, and a thin line that tears the image
        for (int i = 0; i < 600; i++)
        {
            int x = rnd.Next(w), y = rnd.Next(h);
            screen[(VisibleY + y) * w + x] = 0xFFE8E8E8;
        }
        int tear = rnd.Next(h);
        for (int x = 0; x < w; x++)
            screen[(VisibleY + tear) * w + x] = 0xFFFFFFFF;
    }

    // ------------------------------------------------------------------ sound
    double _rwPhase, _rwWobble, _rwNoise1, _rwNoise2;
    uint _rwSeed = 12345;

    /// <summary>
    /// Sound of a tape rewinding, for one frame (20 ms, stereo, AudioFrequency); <paramref name="speed"/>: frames
    /// gone back by frame (higher sound when faster). <paramref name="samples"/>: 2 values per sample.
    /// </summary>
    public void RewindSound(short[] samples, double speed)
    {
        int n = samples.Length / 2;
        double rate = AudioFrequency;
        double f = 260 + 140 * Math.Log2(1 + Math.Abs(speed)) * 2;      // pitch of the motor and the tape
        for (int i = 0; i < n; i++)
        {
            _rwWobble += 2 * Math.PI * 7.5 / rate;                      // the tape that wavers
            double freq = f * (1 + 0.04 * Math.Sin(_rwWobble));
            _rwPhase += freq / rate;
            _rwPhase -= Math.Floor(_rwPhase);
            // a soft square (motor) and its higher whistle
            double tone = Math.Tanh(4 * Math.Sin(2 * Math.PI * _rwPhase)) * 0.18
                        + Math.Sin(2 * Math.PI * _rwPhase * 3.01) * 0.07;
            // hiss: white noise, filtered (a band)
            _rwSeed = _rwSeed * 1664525 + 1013904223;
            double white = ((_rwSeed >> 8) & 0xFFFF) / 32768.0 - 1;
            _rwNoise1 += (white - _rwNoise1) * 0.35;
            _rwNoise2 += (_rwNoise1 - _rwNoise2) * 0.08;
            double hiss = (_rwNoise1 - _rwNoise2) * 0.55;
            // chatter of the sound on the tape going by (clicks at a rhythm that follows the speed)
            double chatter = Math.Sin(2 * Math.PI * _rwPhase * 0.031) > 0.6 ? 0.08 * white : 0;
            double v = (tone + hiss + chatter) * 0.6;
            short s = (short)Math.Clamp(v * 32767, -32767, 32767);
            samples[2 * i] = s;
            samples[2 * i + 1] = s;
        }
    }
}
