using ImageMagick;
using ImageUpscaler.Core;

namespace ImageUpscaler.Testing;

public static class BrandAssets
{
    public static void Generate()
    {
        var folder = AppPaths.EnsureInside(Path.Combine(AppPaths.Root, "assets", "branding"));
        using var source = new MagickImage(Path.Combine(folder, "app-icon.svg"), new MagickReadSettings
        {
            BackgroundColor = MagickColors.Transparent, Width = 256, Height = 256
        });
        source.Write(Path.Combine(folder, "app-icon.png"), MagickFormat.Png);
        using var collection = new MagickImageCollection();
        foreach (var size in new uint[] { 16, 24, 32, 48, 64, 128, 256 })
        {
            var icon = source.Clone(); icon.Resize(size, size); collection.Add(icon);
        }
        collection.Write(Path.Combine(folder, "app.ico"), MagickFormat.Ico);
        using var logo = new MagickImage(Path.Combine(folder, "logo.svg"), new MagickReadSettings { BackgroundColor = MagickColors.Transparent, Width = 256, Height = 256 });
        logo.Write(Path.Combine(folder, "logo.png"), MagickFormat.Png);
    }
}
