using System.Drawing.Imaging;
using SkiaSharp;

namespace ImageUpscaler.UI;

public sealed class CanvasControl : Control
{
    private Bitmap? bitmap;
    public Action<SKCanvas, int, int>? Render { get; set; }
    public CanvasControl()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Dock = DockStyle.Fill;
        TabStop = true;
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width < 1 || Height < 1) return;
        if (bitmap is null || bitmap.Width != Width || bitmap.Height != Height)
        {
            bitmap?.Dispose();
            bitmap = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
        }
        var bits = bitmap.LockBits(new Rectangle(0, 0, Width, Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
        try
        {
            using var surface = SKSurface.Create(new SKImageInfo(Width, Height, SKColorType.Bgra8888, SKAlphaType.Premul), bits.Scan0, bits.Stride);
            Render?.Invoke(surface.Canvas, Width, Height);
            surface.Canvas.Flush();
        }
        finally { bitmap.UnlockBits(bits); }
        e.Graphics.DrawImageUnscaled(bitmap, 0, 0);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { bitmap?.Dispose(); bitmap = null; }
        base.Dispose(disposing);
    }
}
