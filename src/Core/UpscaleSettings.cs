namespace ImageUpscaler.Core;

public enum UpscaleMode { Photo, Illustration, Faithful, PixelArt }
public enum ExportFormat { Png, WebP, Jpg, Avif }

public sealed record UpscaleSettings(int Scale = 4, UpscaleMode Mode = UpscaleMode.Photo,
    ExportFormat Format = ExportFormat.Png, int Quality = 94, string? OutputDirectory = null)
{
    public string Extension => Format switch { ExportFormat.WebP => ".webp", ExportFormat.Jpg => ".jpg", ExportFormat.Avif => ".avif", _ => ".png" };
    public bool UsesAi => Mode is UpscaleMode.Photo or UpscaleMode.Illustration;
    public string OutputTag => Mode switch { UpscaleMode.Photo => "photo-ai", UpscaleMode.Illustration => "image-ai", UpscaleMode.Faithful => "faithful", _ => "pixel-art" };
    public void Validate()
    {
        if (Scale is not (2 or 4 or 8)) throw new ArgumentOutOfRangeException(nameof(Scale));
        if (!Enum.IsDefined(Mode) || !Enum.IsDefined(Format)) throw new ArgumentOutOfRangeException(nameof(Mode));
        if (Quality is < 1 or > 100) throw new ArgumentOutOfRangeException(nameof(Quality));
        AppPaths.EnsureWritable(OutputDirectory ?? AppPaths.Output);
    }
}

public sealed record ImageInfo(uint Width, uint Height, bool HasAlpha, string Format, uint Depth);
public sealed record UpscaleProgress(double Fraction, string Message);
public sealed record UpscaleResult(string Path, uint Width, uint Height, bool HasAlpha, TimeSpan Elapsed, string Engine);
