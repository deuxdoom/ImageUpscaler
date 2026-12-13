using ImageUpscaler.Core;
using ImageUpscaler.Imaging;
using SkiaSharp;

namespace ImageUpscaler.UI;

public sealed class Drawing : IDisposable
{
    private readonly SKTypeface regular = SKTypeface.FromFile(Path.Combine(AppPaths.Assets, "fonts", "Pretendard-Regular.otf"));
    private readonly SKTypeface bold = SKTypeface.FromFile(Path.Combine(AppPaths.Assets, "fonts", "Pretendard-SemiBold.otf"));
    private readonly Dictionary<string, List<SKPath>> icons = new();
    private readonly SKBitmap? brand = SKBitmap.Decode(Path.Combine(AppPaths.Assets, "branding", "app-icon.png"));
    public SKCanvas Canvas { get; set; } = null!;
    // Verification hook: collects every drawn string while set.
    public List<string>? Recorded { get; set; }

    public void Text(string value, float x, float y, float size = 14, SKColor? color = null, bool strong = false)
    {
        Recorded?.Add(value);
        using var font = Font(size, strong);
        using var paint = new SKPaint { Color = color ?? Theme.Text, IsAntialias = true };
        Canvas.DrawText(value, x, y, SKTextAlign.Left, font, paint);
    }

    public void CenterText(string value, SKRect rect, float size = 14, SKColor? color = null, bool strong = false)
    {
        Recorded?.Add(value);
        using var font = Font(size, strong);
        using var paint = new SKPaint { Color = color ?? Theme.Text, IsAntialias = true };
        var metrics = font.Metrics;
        Canvas.DrawText(value, rect.MidX, rect.MidY - (metrics.Ascent + metrics.Descent) / 2, SKTextAlign.Center, font, paint);
    }

    public string Ellipsis(string text, float width, float size = 14)
    {
        using var font = Font(size);
        if (font.MeasureText(text) <= width) return text;
        while (text.Length > 0 && font.MeasureText(text + "…") > width) text = text[..^1];
        return text + "…";
    }

    public float Measure(string text, float size, bool strong = false)
    {
        using var font = Font(size, strong);
        return font.MeasureText(text);
    }

    private SKFont Font(float size, bool strong = false) => new(strong ? bold : regular, size)
    {
        Hinting = SKFontHinting.None, Edging = SKFontEdging.Antialias, Subpixel = true
    };

    public void Rect(SKRect rect, SKColor color, float radius = 0, bool stroke = false, float strokeWidth = 1)
    {
        using var paint = new SKPaint { Color = color, IsAntialias = true,
            Style = stroke ? SKPaintStyle.Stroke : SKPaintStyle.Fill, StrokeWidth = strokeWidth };
        Canvas.DrawRoundRect(rect, radius, radius, paint);
    }

    public void Line(float x1, float y1, float x2, float y2, SKColor color, float width = 1)
    {
        using var paint = new SKPaint { Color = color, IsAntialias = true, StrokeWidth = width, StrokeCap = SKStrokeCap.Round };
        Canvas.DrawLine(x1, y1, x2, y2, paint);
    }

    public void Circle(float x, float y, float radius, SKColor color, bool stroke = false)
    {
        using var paint = new SKPaint { Color = color, IsAntialias = true,
            Style = stroke ? SKPaintStyle.Stroke : SKPaintStyle.Fill, StrokeWidth = 1 };
        Canvas.DrawCircle(x, y, radius, paint);
    }

    public void Icon(string name, float x, float y, float size, SKColor color)
    {
        if (!icons.TryGetValue(name, out var paths))
        {
            var file = Path.Combine(AppPaths.Assets, "icons", name + ".svg");
            paths = File.Exists(file) ? IconPaths.Load(file) : [];
            icons[name] = paths;
        }
        using var paint = new SKPaint { Color = color, IsAntialias = true };
        Canvas.Save(); Canvas.Translate(x, y); Canvas.Scale(size / 24);
        foreach (var path in paths) Canvas.DrawPath(path, paint);
        Canvas.Restore();
    }

    public void Gradient(SKRect rect, float radius, SKColor left, SKColor right)
    {
        using var shader = SKShader.CreateLinearGradient(new(rect.Left, rect.Top), new(rect.Right, rect.Bottom),
            new SKColor[] { left, right }, (float[]?)null, SKShaderTileMode.Clamp);
        using var paint = new SKPaint { Shader = shader, IsAntialias = true };
        Canvas.DrawRoundRect(rect, radius, radius, paint);
    }

    public void Brand(SKRect rect)
    {
        if (brand is null) { Gradient(rect, 10, Theme.Accent, Theme.Mint); Icon("image", rect.Left + 6, rect.Top + 6, rect.Width - 12, Theme.Background); return; }
        using var paint = new SKPaint { IsAntialias = true };
        using var image = SKImage.FromBitmap(brand);
        Canvas.DrawImage(image, rect, new SKSamplingOptions(SKFilterMode.Linear), paint);
    }

    public void SignatureGradient(SKRect rect, float radius)
    {
        using var shader = SKShader.CreateLinearGradient(new(rect.Left, rect.Top), new(rect.Right, rect.Bottom),
            new SKColor[] { Theme.Pink, Theme.Accent, Theme.Blue }, new float[] { 0, .5f, 1 }, SKShaderTileMode.Clamp);
        using var paint = new SKPaint { Shader = shader, IsAntialias = true };
        Canvas.DrawRoundRect(rect, radius, radius, paint);
    }

    public void Dispose()
    {
        regular.Dispose(); bold.Dispose();
        brand?.Dispose();
        foreach (var path in icons.Values.SelectMany(p => p)) path.Dispose();
    }
}
