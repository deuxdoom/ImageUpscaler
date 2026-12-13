using ImageUpscaler.Core;

namespace ImageUpscaler.UI;

internal static class WindowLayout
{
    public static float Scale(float dpiScale, Size area) => Math.Min(dpiScale, Math.Min(area.Width / 1080f, area.Height / 730f));
    public static Size Minimum(float scale) => new((int)(1080 * scale), (int)(730 * scale));
    public static Size Preferred(float scale, Size area) => new(Math.Min(area.Width, (int)(1260 * scale)), Math.Min(area.Height, (int)(820 * scale)));

    // A saved window returns to the monitor it overlaps most, pulled fully inside that working area.
    // It counts as lost (start centered) when that overlap is smaller than a grabbable 120 x 40 strip.
    public static Rectangle? Restore(WindowPlacement? saved, IEnumerable<Rectangle> workingAreas)
    {
        if (saved is null || saved.Width <= 0 || saved.Height <= 0) return null;
        var bounds = new Rectangle(saved.X, saved.Y, saved.Width, saved.Height);
        var best = workingAreas.Select(area => (area, overlap: Rectangle.Intersect(area, bounds)))
            .OrderByDescending(item => (long)item.overlap.Width * item.overlap.Height).FirstOrDefault();
        if (best.overlap.Width < 120 || best.overlap.Height < 40) return null;
        var area = best.area;
        var width = Math.Min(bounds.Width, area.Width); var height = Math.Min(bounds.Height, area.Height);
        return new(Math.Clamp(bounds.X, area.Left, area.Right - width), Math.Clamp(bounds.Y, area.Top, area.Bottom - height), width, height);
    }
}
