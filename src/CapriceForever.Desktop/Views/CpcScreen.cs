// Displays the CPC screen (768 x 272 visible pixels, each line drawn twice in height).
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

    /// <summary>Bilinear filtering when the image is enlarged.</summary>
    public bool Smooth { get => GetValue(SmoothProperty); set => SetValue(SmoothProperty, value); }

    /// <summary>Display aspect ratio: 768 pixels wide for 2 x 272 lines.</summary>
    public const double AspectRatio = CpcMachineAspect;
    const double CpcMachineAspect = 768.0 / 544.0;

    static CpcScreen() => AffectsRender<CpcScreen>(SmoothProperty);

    public CpcScreen()
    {
        ClipToBounds = true;
        Focusable = true;
    }

    /// <summary>Copies the last emulated image (call on the UI thread).</summary>
    public void UpdateFrom(EmulatorRunner runner)
    {
        using (var fb = _bitmap.Lock())
        {
            runner.CopyScreen((uint*)fb.Address, fb.RowBytes);
            // the engine leaves the alpha byte to 0: force opaque pixels
            uint* p = (uint*)fb.Address;
            int count = fb.RowBytes / 4 * fb.Size.Height;
            for (int i = 0; i < count; i++) p[i] |= 0xFF000000u;
        }
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize) => new(768, 544);

    public Rect ImageRect
    {
        get
        {
            var b = Bounds;
            double w = b.Width, h = w / CpcMachineAspect;
            if (h > b.Height) { h = b.Height; w = h * CpcMachineAspect; }
            return new Rect((b.Width - w) / 2, (b.Height - h) / 2, w, h);
        }
    }

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Brushes.Black, new Rect(Bounds.Size));
        using (context.PushRenderOptions(new RenderOptions
        {
            BitmapInterpolationMode = Smooth ? BitmapInterpolationMode.MediumQuality : BitmapInterpolationMode.None
        }))
        {
            context.DrawImage(_bitmap, new Rect(0, 0, CpcMachine.VisibleWidth, CpcMachine.VisibleHeight), ImageRect);
        }
    }
}
