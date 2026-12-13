using ImageMagick;
using ImageUpscaler.Core;
using SkiaSharp;

namespace ImageUpscaler.Imaging;

public static class ImageCodec
{
    public const ulong MaximumOutputPixels = 48_000_000;
    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
        { ".png", ".jpg", ".jpeg", ".avif", ".webp", ".bmp", ".tif", ".tiff" };

    public static void Initialize()
    {
        MagickNET.SetTempDirectory(AppPaths.Temp);
        ResourceLimits.Memory = 256UL * 1024 * 1024;
        ResourceLimits.Disk = 2UL * 1024 * 1024 * 1024;
        ResourceLimits.Thread = 4;
        ResourceLimits.Width = 32768;
        ResourceLimits.Height = 32768;
    }

    public static bool IsSupported(string path) => Extensions.Contains(Path.GetExtension(path));

    public static ImageInfo Inspect(string path)
    {
        if (!IsSupported(path)) throw new IOException(T("PNG, JPG, AVIF, WebP, BMP, TIFF 이미지를 선택해 주세요.", "Please choose a PNG, JPG, AVIF, WebP, BMP or TIFF image."));
        using var frames = new MagickImageCollection();
        using var input = File.OpenRead(path);
        ImageContainer.Validate(input);
        frames.Ping(input);
        if (frames.Count != 1) throw new IOException(T("애니메이션 또는 다중 페이지 이미지는 지원하지 않습니다.", "Animated or multi-page images are not supported."));
        var header = frames[0];
        if (header.Format is not (MagickFormat.Png or MagickFormat.Jpeg or MagickFormat.WebP or MagickFormat.Avif
            or MagickFormat.Bmp or MagickFormat.Bmp2 or MagickFormat.Bmp3 or MagickFormat.Tiff or MagickFormat.Tiff64))
            throw ImageContainer.Unsupported();
        if ((ulong)header.Width * header.Height > MaximumOutputPixels)
            throw new IOException(T("이미지가 너무 큽니다. 최대 4,800만 픽셀까지 읽을 수 있습니다.", "The image is too large. Up to 48 megapixels can be read."));
        var rotate = header.Orientation is OrientationType.LeftBottom or OrientationType.LeftTop or OrientationType.RightBottom or OrientationType.RightTop;
        return new(rotate ? header.Height : header.Width, rotate ? header.Width : header.Height,
            header.HasAlpha, header.Format.ToString(), header.Depth);
    }

    public static MagickImage Load(string path) => Load(path, out _);

    private static MagickImage Load(string path, out ImageInfo header)
    {
        // Keep the file read-locked across header inspection and decoding so a writer cannot swap frames.
        using var input = File.OpenRead(path);
        header = Inspect(path);
        var image = new MagickImage(input);
        try
        {
            if ((ulong)image.Width * image.Height > MaximumOutputPixels || image.Width > 32768 || image.Height > 32768)
                throw new IOException(T("이미지가 처리 크기 한도를 초과합니다.", "The image exceeds the processing size limit."));
            image.AutoOrient();
            if (image.HasAlpha && image.IsOpaque) image.Alpha(AlphaOption.Off);
            if (image.GetColorProfile() is not null) image.TransformColorSpace(ColorProfiles.SRGB);
            else image.ColorSpace = ColorSpace.sRGB;
            image.Depth = 8;
            return image;
        }
        catch { image.Dispose(); throw; }
    }

    public static SKBitmap Preview(string path, uint maxSide = 1600)
    {
        using var image = Load(path);
        image.Resize(new MagickGeometry(maxSide, maxSide) { Greater = true });
        return SKBitmap.Decode(image.ToByteArray(MagickFormat.Png)) ?? throw new IOException(T("미리보기를 읽을 수 없습니다.", "Could not decode the preview."));
    }

    public static (ImageInfo Info, SKBitmap Thumbnail) ReadForQueue(string path)
    {
        using var image = Load(path, out var header);
        var info = header with { Width = image.Width, Height = image.Height, HasAlpha = image.HasAlpha };
        image.Resize(new MagickGeometry(128, 128) { Greater = true });
        return (info, SKBitmap.Decode(image.ToByteArray(MagickFormat.Png)) ?? throw new IOException(T("이미지 썸네일을 읽을 수 없습니다.", "Could not decode the thumbnail.")));
    }

    public static void Export(MagickImage image, string path, UpscaleSettings settings)
    {
        AppPaths.EnsureWritable(path);
        if (image.HasAlpha && image.IsOpaque) image.Alpha(AlphaOption.Off);
        if (image.HasAlpha && settings.Format == ExportFormat.Jpg)
            throw new IOException(T("JPG는 투명도를 지원하지 않습니다. PNG, WebP 또는 AVIF를 선택해 주세요.", "JPG does not support transparency. Choose PNG, WebP or AVIF."));
        if (image.HasAlpha) { image.BackgroundColor = MagickColors.Black; image.Alpha(AlphaOption.Background); }
        image.Strip(); // Remove stale EXIF dimensions/orientation and potentially private metadata.
        image.SetProfile(ColorProfiles.SRGB);
        image.Depth = 8;
        image.Quality = (uint)settings.Quality;
        image.Format = settings.Format switch
        {
            ExportFormat.WebP => MagickFormat.WebP,
            ExportFormat.Jpg => MagickFormat.Jpeg,
            ExportFormat.Avif => MagickFormat.Avif,
            _ => MagickFormat.Png
        };
        if (settings.Format == ExportFormat.WebP) image.Settings.SetDefine(MagickFormat.WebP, "lossless", "true");
        if (settings.Format == ExportFormat.Avif)
        {
            image.Settings.SetDefine(MagickFormat.Heic, "speed", "6");
            image.Settings.SetDefine(MagickFormat.Heic, "chroma", "444");
        }
        using (var output = File.Create(path)) image.Write(output);
        using var check = new MagickImage();
        using var encoded = File.OpenRead(path);
        check.Ping(encoded);
        if (check.Width != image.Width || check.Height != image.Height || (image.HasAlpha && !check.HasAlpha))
            throw new IOException(T("저장한 이미지의 크기 또는 투명도 검증에 실패했습니다.", "The saved image failed the size or transparency check."));
    }
}
