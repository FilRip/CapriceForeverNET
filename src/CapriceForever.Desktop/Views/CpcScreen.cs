// Displays the CPC screen (768 x 272 visible pixels, each line drawn twice in height),
// with the display options: smoothing, integer zoom and scanlines.
using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using CapriceForever.Core.Host;
using CapriceForever.Desktop.Emulation;

namespace CapriceForever.Desktop.Views;

public sealed unsafe class CpcScreen : Control
{
    readonly WriteableBitmap _bitmap = new(
        new PixelSize(CpcMachine.VisibleWidth, CpcMachine.VisibleHeight),
        new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);

    public static readonly StyledProperty<bool> SmoothProperty =
        AvaloniaProperty.Register<CpcScreen, bool>(nameof(Smooth), true);
    /// <summary>Keeps the proportions of the CPC screen (black bars); false = the image fills the whole area.</summary>
    public static readonly StyledProperty<bool> KeepAspectProperty =
        AvaloniaProperty.Register<CpcScreen, bool>(nameof(KeepAspect), true);
    public bool KeepAspect
    {
        get => GetValue(KeepAspectProperty); set => SetValue(KeepAspectProperty, value);
    }

    public static readonly StyledProperty<bool> IntegerScaleProperty =
        AvaloniaProperty.Register<CpcScreen, bool>(nameof(IntegerScale));
    public static readonly StyledProperty<double> ScanlinesProperty =
        AvaloniaProperty.Register<CpcScreen, double>(nameof(Scanlines));

    /// <summary>Bilinear filtering when the image is enlarged.</summary>
    public bool Smooth
    {
        get => GetValue(SmoothProperty); set => SetValue(SmoothProperty, value);
    }
    /// <summary>Integer zoom: every CPC pixel has exactly the same size on the screen.</summary>
    public bool IntegerScale
    {
        get => GetValue(IntegerScaleProperty); set => SetValue(IntegerScaleProperty, value);
    }
    /// <summary>Darkening of the gap between two CPC lines (0 = no scanlines, 1 = black).</summary>
    public double Scanlines
    {
        get => GetValue(ScanlinesProperty); set => SetValue(ScanlinesProperty, value);
    }

    /// <summary>Display aspect ratio: 768 pixels wide for 2 x 272 lines.</summary>
    public const double AspectRatio = CpcMachineAspect;
    const double CpcMachineAspect = 768.0 / 544.0;

    /// <summary>The beam of the video drawn over the image (Z80 debugger, paused): the pixel and the line; null: none.</summary>
    public (int X, int Y)? Beam { get; private set; }
    bool _beamWhite;

    /// <summary>Shows the beam (a line across the whole image in height and one in width, crossing at its place) in white or black.</summary>
    public void ShowBeam((int X, int Y)? beam, bool white)
    {
        if (Beam == beam && _beamWhite == white)
            return;
        Beam = beam;
        _beamWhite = white;
        InvalidateVisual();
    }

    static CpcScreen() => AffectsRender<CpcScreen>(SmoothProperty, IntegerScaleProperty, ScanlinesProperty, KeepAspectProperty);

    public CpcScreen()
    {
        ClipToBounds = true;
        Focusable = true;
    }

    /// <summary>Copies the last emulated image (call on the UI thread).</summary>
    public void UpdateFrom(EmulatorRunner runner)
    {
        using (ILockedFramebuffer fb = _bitmap.Lock())
        {
            runner.CopyScreen((uint*)fb.Address, fb.RowBytes);
            // the engine leaves the alpha byte to 0: force opaque pixels
            uint* p = (uint*)fb.Address;
            int count = fb.RowBytes / 4 * fb.Size.Height;
            for (int i = 0; i < count; i++)
                p[i] |= 0xFF000000u;
        }
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize) => new(768, 544);

    double Scaling => TopLevel.GetTopLevel(this)?.RenderScaling ?? 1.0;

    public Rect ImageRect
    {
        get
        {
            Rect b = Bounds;
            double w = b.Width, h = w / CpcMachineAspect;
            if (h > b.Height)
            {
                h = b.Height;
                w = h * CpcMachineAspect;
            }
            if (!KeepAspect)
            {
                // stretched over the whole window (or screen): the zoom in whole pixels does not apply
                w = b.Width;
                h = b.Height;
            }
            else if (IntegerScale)
            {
                // whole number of physical pixels per CPC pixel (half a zoom step when the window is small)
                double s = Scaling;
                double k = Math.Floor(Math.Min(b.Width * s / 768.0, b.Height * s / 544.0));
                if (k >= 1)
                {
                    w = 768.0 * k / s;
                    h = 544.0 * k / s;
                }
            }
            double x = Math.Round((b.Width - w) / 2 * Scaling) / Scaling;
            double y = Math.Round((b.Height - h) / 2 * Scaling) / Scaling;
            return new Rect(x, y, w, h);
        }
    }

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Brushes.Black, new Rect(Bounds.Size));
        Rect rect = ImageRect;
        using (context.PushRenderOptions(new RenderOptions
        {
            BitmapInterpolationMode = Smooth ? BitmapInterpolationMode.MediumQuality : BitmapInterpolationMode.None
        }))
            context.DrawImage(_bitmap, new Rect(0, 0, CpcMachine.VisibleWidth, CpcMachine.VisibleHeight), rect);

        // Scanlines: the lower half of each CPC line is darkened (only when a line is at least
        // 2 physical pixels high, otherwise they would make moiré patterns)
        double lines = CpcMachine.VisibleHeight;
        double lineHeight = rect.Height / lines;
        if (Scanlines > 0 && lineHeight * Scaling >= 2)
        {
            SolidColorBrush brush = new(Colors.Black, Math.Clamp(Scanlines, 0, 1));
            double s = Scaling;
            for (int i = 0; i < lines; i++)
            {
                // aligned on physical pixels
                double top = Math.Round((rect.Y + (i + 0.5) * lineHeight) * s) / s;
                double bottom = Math.Round((rect.Y + (i + 1) * lineHeight) * s) / s;
                if (bottom > top)
                    context.FillRectangle(brush, new Rect(rect.X, top, rect.Width, bottom - top));
            }
        }

        // the beam of the video: a line in height at its pixel, a line in width at its line (one CPC line high)
        if (Beam is (int bx, int by))
        {
            IBrush brush = _beamWhite ? Brushes.White : Brushes.Black;
            double px = rect.Width / CpcMachine.VisibleWidth, py = rect.Height / CpcMachine.VisibleHeight;
            double thin = 2 / Scaling;
            if (bx >= 0 && bx < CpcMachine.VisibleWidth)
                context.FillRectangle(brush, new Rect(rect.X + bx * px, rect.Y, Math.Max(thin, px * 2), rect.Height));
            if (by >= 0 && by < CpcMachine.VisibleHeight)
                context.FillRectangle(brush, new Rect(rect.X, rect.Y + by * py, rect.Width, Math.Max(thin, py)));
        }
    }
}
