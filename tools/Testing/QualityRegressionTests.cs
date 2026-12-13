using System.Security.Cryptography;
using System.Text.Json;
using ImageMagick;
using ImageUpscaler.Core;
using ImageUpscaler.Engine;
using ImageUpscaler.Imaging;

namespace ImageUpscaler.Testing;

public static class QualityRegressionTests
{
    public static async Task<int> RunAsync(string input, string report, string? damaged)
    {
        var hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(input)));
        var checks = new List<object>(); int passed = 0, failed = 0;
        using var original = ImageCodec.Load(input);
        // Regression outputs are disposable; keep them out of the project and start each run empty.
        var outputs = AppPaths.EnsureTemporary(Path.Combine(AppPaths.Temp, "quality-regression"));
        if (Directory.Exists(outputs)) Directory.Delete(outputs, true);
        foreach (var mode in Enum.GetValues<UpscaleMode>())
        {
            foreach (var scale in new[] { 2, 4, 8 })
            {
                try
                {
                    var options = new UpscaleSettings(scale, mode, OutputDirectory: outputs);
                    var result = await UpscalePipeline.RunAsync(input, options, null, default);
                    using var image = ImageCodec.Load(result.Path);
                    var metrics = OutputIntegrity.Measure(original, image);
                    if (image.Width != original.Width * (uint)scale || image.Height != original.Height * (uint)scale || original.HasAlpha != image.HasAlpha || metrics.ColorError > .12 || metrics.NeighborNoise > .10)
                        throw new IOException("dimensions/alpha/color coherence mismatch: " + metrics);
                    using var expectedAlpha = AlphaEdges.Extract(original);
                    var alphaError = 0;
                    if (expectedAlpha is not null)
                    {
                        expectedAlpha.FilterType = mode == UpscaleMode.PixelArt ? FilterType.Point : FilterType.Triangle;
                        expectedAlpha.Resize(image.Width, image.Height);
                        using var expectedPixels = expectedAlpha.GetPixels(); using var actualPixels = image.GetPixels();
                        var a = expectedPixels.ToByteArray(PixelMapping.RGB)!; var b = actualPixels.ToByteArray(PixelMapping.RGBA)!;
                        for (var i = 0; i < a.Length / 3; i++) alphaError = Math.Max(alphaError, Math.Abs(a[i * 3] - b[i * 4 + 3]));
                        if (alphaError > 1) throw new IOException("full alpha coverage differs: " + alphaError);
                    }
                    checks.Add(new { Mode = mode.ToString(), Scale = scale, Passed = true, Output = Path.GetFileName(result.Path), metrics.ColorError, metrics.NeighborNoise, AlphaMaximumError = alphaError }); passed++;
                }
                catch (Exception ex) { checks.Add(new { Mode = mode.ToString(), Scale = scale, Passed = false, Detail = ex.Message }); failed++; }
            }
        }
        if (damaged is not null)
        {
            using var corrupt = ImageCodec.Load(damaged);
            var metrics = OutputIntegrity.Measure(original, corrupt);
            var rejected = false;
            try { OutputIntegrity.Validate(original, corrupt); } catch (IOException) { rejected = true; }
            checks.Add(new { Name = "reported corrupted RGB output rejected", Passed = rejected, metrics.ColorError, metrics.NeighborNoise });
            if (rejected) passed++; else failed++;
        }
        var stable = hash == Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(input)));
        if (!stable) failed++;
        File.WriteAllText(AppPaths.EnsureInside(report), JsonSerializer.Serialize(new { Date = DateTime.UtcNow, SourceName = Path.GetFileName(input), SourceSha256 = hash, SourceUnchanged = stable, Passed = passed, Failed = failed, Checks = checks }, new JsonSerializerOptions { WriteIndented = true }));
        return failed == 0 ? 0 : 1;
    }
}
