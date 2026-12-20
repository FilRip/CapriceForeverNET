// Screenshots of the scripts (TDrawingContext::SaveScreenshot / CompareScreenshot): screenshot= saves the CPC
// screen at 384 x 272 (one pixel per mode 1 pixel), screenshotmode2= at 768 x 544 (mode 2 pixels, lines doubled),
// in PNG (or BMP if the name ends with .bmp). screendiff= compares the screen with such a file.
using System;
using System.IO;
using CapriceForever.Core.Host;
using SkiaSharp;

namespace CapriceForever.Desktop.Scripts;

static unsafe class ScriptScreen
{
    /// <summary>The visible screen of the CPC in 0x00RRGGBB, at the size of the screenshot.</summary>
    static (uint[] Pixels, int Width, int Height) Capture(CpcMachine m, bool mode2)
    {
        int sw = CpcMachine.VisibleWidth, sh = CpcMachine.VisibleHeight;
        int w = mode2 ? sw : sw / 2, h = mode2 ? sh * 2 : sh;
        uint[] pixels = new uint[w * h];
        uint* src = m.ScreenBits + CpcMachine.VisibleY * CpcMachine.ScreenWidth;
        for (int y = 0; y < h; y++)
        {
            uint* line = src + (mode2 ? y / 2 : y) * CpcMachine.ScreenWidth;
            for (int x = 0; x < w; x++)
                pixels[y * w + x] = line[mode2 ? x : x * 2] & 0xFFFFFF;
        }
        return (pixels, w, h);
    }

    public static void Save(CpcMachine m, string path, bool mode2)
    {
        (uint[] pixels, int w, int h) = Capture(m, mode2);
        string dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        using SKBitmap bitmap = ToBitmap(pixels, w, h);
        SKEncodedImageFormat format = path.EndsWith(".bmp", StringComparison.OrdinalIgnoreCase) ? SKEncodedImageFormat.Bmp : SKEncodedImageFormat.Png;
        using SKData data = bitmap.Encode(format, 100) ?? bitmap.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(path, data.ToArray());
    }

    /// <summary>The screen is the same as the image of the file (size and every pixel).</summary>
    public static bool Equals(CpcMachine m, string path, bool mode2)
    {
        if (!File.Exists(path))
            return false;
        using SKBitmap file = SKBitmap.Decode(path);
        if (file == null)
            return false;
        (uint[] pixels, int w, int h) = Capture(m, mode2);
        if (file.Width != w || file.Height != h)
            return false;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                SKColor c = file.GetPixel(x, y);
                uint rgb = (uint)(c.Red << 16 | c.Green << 8 | c.Blue);
                if (rgb != pixels[y * w + x])
                    return false;
            }
        return true;
    }

    static SKBitmap ToBitmap(uint[] pixels, int w, int h)
    {
        SKBitmap bitmap = new(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Opaque));
        Span<uint> span = new((void*)bitmap.GetPixels(), w * h);
        for (int i = 0; i < pixels.Length; i++)
            span[i] = pixels[i] | 0xFF000000;
        return bitmap;
    }
}
