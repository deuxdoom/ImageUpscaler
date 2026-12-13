using System.Xml.Linq;
using SkiaSharp;

namespace ImageUpscaler.Imaging;

internal static class IconPaths
{
    public static List<SKPath> Load(string file)
    {
        var paths = new List<SKPath>();
        try
        {
            foreach (var node in XDocument.Load(file).Descendants().Where(e => e.Name.LocalName == "path"))
                if (SKPath.ParseSvgPathData((string?)node.Attribute("d") ?? "") is { } path) paths.Add(path);
            return paths;
        }
        catch { foreach (var path in paths) path.Dispose(); throw; }
    }
}
