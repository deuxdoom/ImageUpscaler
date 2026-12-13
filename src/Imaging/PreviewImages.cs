using SkiaSharp;

namespace ImageUpscaler.Imaging;

internal sealed class PreviewImages : IDisposable
{
    private SKBitmap? original;
    private SKBitmap? result;
    private PreviewImages(SKBitmap original, SKBitmap? result) { this.original = original; this.result = result; }

    public static PreviewImages Load(string source, string? output, Func<string, SKBitmap>? loader = null)
    {
        loader ??= path => ImageCodec.Preview(path);
        var original = loader(source);
        try { return new(original, output is null ? null : loader(output)); }
        catch { original.Dispose(); throw; }
    }

    public (SKBitmap Original, SKBitmap? Result) Take()
    {
        var images = (original!, result);
        original = result = null;
        return images;
    }
    public void Dispose() { original?.Dispose(); result?.Dispose(); }
}
