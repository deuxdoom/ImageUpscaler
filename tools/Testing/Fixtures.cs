using ImageMagick;
using SkiaSharp;

namespace ImageUpscaler.Testing;

public static class Fixtures
{
    public static void CreateOpaque(string path)
    {
        var bytes = new byte[96 * 72 * 4];
        for (var y = 0; y < 72; y++) for (var x = 0; x < 96; x++)
        {
            var i = (y * 96 + x) * 4;
            bytes[i] = (byte)(40 + x * 2); bytes[i + 1] = (byte)(30 + y * 3); bytes[i + 2] = (byte)((x / 6 + y / 6) % 2 == 0 ? 65 : 200); bytes[i + 3] = 255;
        }
        using var image = new MagickImage(bytes, new PixelReadSettings(96, 72, StorageType.Char, PixelMapping.RGBA));
        image.Alpha(AlphaOption.Off); image.Write(path);
    }

    public static void CreateAlpha(string path)
    {
        var bytes = new byte[32 * 24 * 4];
        for (var y = 0; y < 24; y++) for (var x = 0; x < 32; x++)
        {
            var i = (y * 32 + x) * 4;
            var distance = Math.Sqrt(Math.Pow((x - 15.5) / 12, 2) + Math.Pow((y - 11.5) / 8, 2));
            var alpha = (byte)Math.Clamp((1.1 - distance) * 1020, 0, 255);
            bytes[i] = alpha > 0 ? (byte)240 : (byte)0; bytes[i + 1] = alpha > 0 ? (byte)80 : (byte)0; bytes[i + 2] = alpha > 0 ? (byte)32 : (byte)0; bytes[i + 3] = alpha;
        }
        using var image = new MagickImage(bytes, new PixelReadSettings(32, 24, StorageType.Char, PixelMapping.RGBA)); image.Write(path);
    }

    public static void CreateArtwork(string path)
    {
        using var surface = SKSurface.Create(new SKImageInfo(240, 180));
        var c = surface.Canvas; c.Clear(SKColor.Parse("#131A35"));
        using var paint = new SKPaint { IsAntialias = true };
        using var shader = SKShader.CreateLinearGradient(new(0, 0), new(240, 180), new SKColor[] { SKColor.Parse("#DFA5A1"), SKColor.Parse("#786AAF"), SKColor.Parse("#293951") }, (float[]?)null, SKShaderTileMode.Clamp);
        paint.Shader = shader; c.DrawRect(0, 0, 240, 180, paint); paint.Shader = null;
        paint.Color = SKColor.Parse("#FFF0CC"); c.DrawCircle(161, 57, 27, paint);
        DrawMountain(c, paint, "#525B83", [(0, 144), (64, 53), (95, 112), (122, 75), (180, 148), (240, 75), (240, 180), (0, 180)]);
        DrawMountain(c, paint, "#283D57", [(0, 151), (37, 113), (80, 151), (139, 88), (208, 161), (240, 134), (240, 180), (0, 180)]);
        paint.Color = SKColor.Parse("#8CBAAD"); c.DrawRect(0, 160, 240, 20, paint);
        paint.Color = SKColor.Parse("#B6D6BF"); paint.StrokeWidth = 1;
        for (var i = 0; i < 12; i++) c.DrawLine(45 + i * 7, 162 + i % 3 * 5, 95 + i * 4, 162 + i % 3 * 5, paint);
        using var image = surface.Snapshot(); using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        using var file = File.Create(path); data.SaveTo(file);
    }

    private static void DrawMountain(SKCanvas c, SKPaint paint, string color, (float X, float Y)[] points)
    {
        using var path = new SKPath(); path.MoveTo(points[0].X, points[0].Y);
        foreach (var p in points.Skip(1)) path.LineTo(p.X, p.Y);
        path.Close(); paint.Color = SKColor.Parse(color); c.DrawPath(path, paint);
    }
}
