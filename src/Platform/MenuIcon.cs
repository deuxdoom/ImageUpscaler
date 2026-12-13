using ImageUpscaler.Core;
using ImageUpscaler.Imaging;
using SkiaSharp;

namespace ImageUpscaler.Platform;

internal static class MenuIcon
{
    public static Bitmap Load(string name, int pixels)
    {
        using var bitmap = new SKBitmap(pixels, pixels, SKColorType.Bgra8888, SKAlphaType.Premul);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.Transparent); canvas.Scale(pixels / 24f);
            using var paint = new SKPaint { IsAntialias = true, Color = SKColor.Parse("#EFF1F6") };
            var paths = IconPaths.Load(Path.Combine(AppPaths.Assets, "icons", name + ".svg"));
            try
            {
                foreach (var path in paths) canvas.DrawPath(path, paint);
            }
            finally { foreach (var path in paths) path.Dispose(); }
        }
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        using var stream = new MemoryStream(data.ToArray());
        using var decoded = new Bitmap(stream);
        return new Bitmap(decoded);
    }
}
