using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using ImageMagick;
using ImageUpscaler.Core;
using ImageUpscaler.Engine;
using ImageUpscaler.Imaging;
using ImageUpscaler.Platform;

namespace ImageUpscaler.Testing;

public static class SelfTests
{
    private sealed record Check(string Name, bool Passed, double Seconds, string Detail);
    private static readonly List<Check> checks = [];
    public static string Work { get; private set; } = "";
    private static string Output => Path.Combine(Work, "output");

    public static async Task<int> RunAsync(string[] args)
    {
        Work = AppPaths.EnsureTemporary(Path.Combine(AppPaths.Temp, "verification"));
        Directory.CreateDirectory(Work);
        var report = args.Length > 0 ? AppPaths.EnsureInside(args[0]) : Path.Combine(AppPaths.Root, "tools", "reports", "verification.json");
        checks.Clear();
        var opaque = Path.Combine(Work, "format source.png");
        var transparent = Path.Combine(Work, "투명 경계.png");
        Fixtures.CreateOpaque(opaque); Fixtures.CreateAlpha(transparent);
        Fixtures.CreateArtwork(Path.Combine(Work, "Aurora study.png"));
        var sourceHash = SHA256.HashData(File.ReadAllBytes(transparent));

        foreach (var format in Enum.GetValues<ExportFormat>())
        {
            var input = Path.Combine(Work, "input-" + format + new UpscaleSettings(Format: format).Extension);
            await CheckAsync("decode + encode " + format, async () =>
            {
                using var original = ImageCodec.Load(opaque);
                ImageCodec.Export(original, input, new(Format: format));
                var info = ImageCodec.Inspect(input);
                Assert(info.Width == 96 && info.Height == 72, "codec input size");
                foreach (var scale in new[] { 2, 4, 8 })
                {
                    var result = await Run(input, new(scale, UpscaleMode.Faithful, format));
                    Validate(result, 96U * (uint)scale, 72U * (uint)scale);
                }
                return "real codec round-trip and 2×/4×/8× pipeline";
            });
        }
        foreach (var format in new[] { ExportFormat.Png, ExportFormat.WebP, ExportFormat.Avif })
        {
            await CheckAsync("transparent " + format, async () =>
            {
                var result = await Run(transparent, new(4, UpscaleMode.Faithful, format));
                using var output = ImageCodec.Load(result.Path);
                Assert(output.HasAlpha, "alpha channel lost");
                var data = Pixels(output);
                Assert(data[3] == 0, "corner must stay fully transparent");
                var center = ((int)output.Height / 2 * (int)output.Width + (int)output.Width / 2) * 4;
                Assert(data[center + 3] >= 253, "opaque center changed");
                var semi = 0; var darkEdges = 0;
                for (var i = 0; i < data.Length; i += 4)
                    if (data[i + 3] is > 20 and < 230) { semi++; if (data[i] < 220) darkEdges++; }
                Assert(semi > 0, "fractional coverage lost");
                Assert(darkEdges < semi / 100 + 1, $"dark transparent-edge pixels: {darkEdges}/{semi}");
                return $"alpha 0 / 255 / fractional; dark fringes {darkEdges}/{semi}";
            });
        }
        await CheckAsync("indexed PNG preserves visible colors and transparency", async () =>
        {
            var path = Path.Combine(Work, "palette.png");
            byte[] pattern = [255, 0, 0, 255, 0, 255, 0, 255, 0, 0, 0, 0];
            using (var sample = new MagickImage(pattern, new PixelReadSettings(3, 1, StorageType.Char, PixelMapping.RGBA)))
                sample.Write(path, MagickFormat.Png8);
            Assert(File.ReadAllBytes(path)[25] == 3, "expected a palette PNG");
            var result = await Run(path, new(8, UpscaleMode.PixelArt));
            using var output = ImageCodec.Load(result.Path);
            var actual = Pixels(output);
            for (var y = 0; y < 8; y++)
            for (var x = 0; x < 24; x++)
            {
                var i = (y * 24 + x) * 4;
                if (x >= 16) Assert(actual[i + 3] == 0, "palette transparency lost");
                else Assert(actual.AsSpan(i, 4).SequenceEqual(pattern.AsSpan(x / 8 * 4, 4)), "palette color shifted");
            }
            return "every visible RGB and alpha sample in 24x8 verified";
        });
        await CheckAsync("one-pixel fully transparent PNG stays invisible", async () =>
        {
            var path = Path.Combine(Work, "clear.png");
            using (var sample = new MagickImage(MagickColors.Transparent, 1, 1)) sample.Write(path);
            foreach (var mode in new[] { UpscaleMode.Faithful, UpscaleMode.PixelArt })
            {
                var result = await Run(path, new(8, mode));
                using var output = ImageCodec.Load(result.Path);
                var data = Pixels(output);
                Assert(data.Length == 8 * 8 * 4 && data.Where((_, i) => i % 4 == 3).All(value => value == 0), "unexpected opacity");
            }
            return "both CPU modes preserve all-zero alpha through two passes";
        });
        await CheckAsync("grayscale PNG and CMYK JPEG normalize to visible RGB", async () =>
        {
            var gray = Path.Combine(Work, "gray.png");
            using (var sample = new MagickImage(MagickColors.Gray, 1, 13))
            { sample.ColorType = ColorType.Grayscale; sample.Write(gray); }
            Assert(File.ReadAllBytes(gray)[25] == 0, "expected grayscale PNG");
            var gr = await Run(gray, new(4, UpscaleMode.Faithful));
            using var neutral = ImageCodec.Load(gr.Path);
            var rgb = Pixels(neutral);
            Assert(gr.Width == 4 && gr.Height == 52 && rgb[0] == rgb[1] && rgb[1] == rgb[2] && rgb[0] is > 100 and < 155,
                "grayscale changed tone");
            var cmyk = Path.Combine(Work, "print.jpg");
            using (var sample = new MagickImage(MagickColors.Red, 17, 9))
            { sample.ColorSpace = ColorSpace.CMYK; sample.Write(cmyk); }
            using (var encoded = new MagickImage(cmyk)) Assert(encoded.ColorSpace == ColorSpace.CMYK, "expected CMYK JPEG");
            var print = await Run(cmyk, new(2, UpscaleMode.Faithful));
            using var red = ImageCodec.Load(print.Path);
            var color = Pixels(red);
            Assert(color[0] > 230 && color[1] < 15 && color[2] < 15 && color[3] == 255, "red CMYK swatch failed");
            return "1x13 neutral grayscale and opaque red CMYK swatches";
        });
        await CheckAsync("pixel art alpha exact", async () =>
        {
            var result = await Run(transparent, new(8, UpscaleMode.PixelArt));
            using var original = ImageCodec.Load(transparent); using var output = ImageCodec.Load(result.Path);
            var a = Pixels(original); var b = Pixels(output);
            for (var y = 0; y < output.Height; y++) for (var x = 0; x < output.Width; x++)
                Assert(b[(y * output.Width + x) * 4 + 3] == a[(y / 8 * original.Width + x / 8) * 4 + 3], "pixel alpha not replicated exactly");
            return "every output alpha equals its source pixel";
        });
        await CheckAsync("redundant opaque alpha + WebP/JPG", async () =>
        {
            var artwork = Path.Combine(Work, "Aurora study.png");
            var decoded = ImageCodec.ReadForQueue(artwork); decoded.Thumbnail.Dispose();
            Assert(!decoded.Info.HasAlpha, "opaque alpha still reported as transparency");
            var webp = await Run(artwork, new(4, UpscaleMode.Illustration, ExportFormat.WebP)); Validate(webp, 960, 720);
            var jpeg = await Run(artwork, new(2, UpscaleMode.Faithful, ExportFormat.Jpg)); Validate(jpeg, 480, 360);
            return "redundant alpha removed; codec alpha optimization is valid";
        });
        await CheckAsync("transparent JPG rejected", async () =>
        {
            await ExpectFailure(() => Run(transparent, new(4, UpscaleMode.Photo, ExportFormat.Jpg)));
            return "no flattening or silent transparency loss";
        });
        await CheckAsync("source preserved + duplicate names", async () =>
        {
            var a = await Run(transparent, new(2, UpscaleMode.Faithful)); var bytes = File.ReadAllBytes(a.Path);
            var b = await Run(transparent, new(2, UpscaleMode.Faithful));
            Assert(a.Path != b.Path && File.ReadAllBytes(a.Path).SequenceEqual(bytes), "existing output overwritten");
            Assert(Path.GetFileName(a.Path).Contains("-faithful-2x") && Path.GetFileName(b.Path).Contains("-faithful-2x-"), "model tag/duplicate suffix missing");
            Assert(SHA256.HashData(File.ReadAllBytes(transparent)).SequenceEqual(sourceHash), "source changed");
            return "source hash stable; hyphen model/scale tag; duplicate numbered suffix";
        });
        await CheckAsync("corrupt input rejected", async () =>
        {
            var path = Path.Combine(Work, "broken.png"); File.WriteAllText(path, "not an image");
            await ExpectFailure(() => Run(path, new(2, UpscaleMode.Faithful)));
            return "decoder failure reported without result";
        });
        await CheckAsync("PNG animation and disguised unsupported data rejected", () =>
        {
            var path = Path.Combine(Work, "animation.png");
            // Two 1x1 RGBA frames, red followed by blue. A PNG-only decoder sees a valid red pixel.
            File.WriteAllBytes(path, Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAACGFjVEwAAAACAAAAAPONk3AAAAAaZmNUTAAAAAAAAAABAAAAAQAAAAAAAAAAAAEACgAAWn8w0AAAABBJREFUeAEBBQD6/wD/AAD/BQAB//pciNEAAAAaZmNUTAAAAAEAAAABAAAAAQAAAAAAAAAAAAEACgAAwQzaBAAAABRmZEFUAAAAAngBAQUA+v8AAAD//wMCAf98LiDJAAAAAElFTkSuQmCC"));
            using (var still = new MagickImage(path)) Assert(still.Width == 1 && still.Height == 1, "invalid APNG fixture");
            ExpectSyncFailure(() => ImageCodec.Inspect(path));
            using (var gif = new MagickImage(MagickColors.Red, 4, 4)) gif.Write(path, MagickFormat.Gif);
            ExpectSyncFailure(() => ImageCodec.Load(path).Dispose());
            return Task.FromResult("APNG and GIF with a .png extension refused");
        });
        await CheckAsync("BMP and TIFF decode; multipage TIFF refused", async () =>
        {
            foreach (var extension in new[] { ".bmp", ".tif", ".tiff" })
            {
                var path = Path.Combine(Work, "still" + extension);
                using (var image = new MagickImage(MagickColors.Green, 7, 11)) image.Write(path);
                Validate(await Run(path, new(2, UpscaleMode.PixelArt)), 14, 22);
            }
            using var pages = new MagickImageCollection();
            pages.Add(new MagickImage(MagickColors.Black, 5, 6));
            pages.Add(new MagickImage(MagickColors.White, 5, 6));
            var multi = Path.Combine(Work, "pages.tif"); pages.Write(multi);
            ExpectSyncFailure(() => ImageCodec.Inspect(multi));
            return "portrait BMP and TIFF in both extensions, two-page TIFF rejected";
        });
        await CheckAsync("WebP side limit concerns final output, not AI intermediate", async () =>
        {
            var webp = new UpscaleSettings(2, UpscaleMode.Faithful, ExportFormat.WebP);
            var path = Path.Combine(Work, "wide.png");
            using (var wide = new MagickImage(MagickColors.Blue, 8191, 4)) wide.Write(path);
            Validate(await Run(path, webp), 16382, 8);
            UpscalePipeline.ValidateWorkingSize(8191, 4, webp with { Mode = UpscaleMode.Photo });
            using (var tall = new MagickImage(MagickColors.Blue, 4, 8192)) tall.Write(path);
            var info = ImageCodec.Inspect(path);
            Assert(UpscalePreflight.Issue(info, webp)?.Contains("WebP") == true, "missing WebP preflight");
            await ExpectFailure(() => Run(path, webp));
            Validate(await Run(path, webp with { Format = ExportFormat.Png }), 8, 16384);
            return "16382px WebP accepted, 16384px blocked, 16384px PNG accepted";
        });
        await CheckAsync("animated WebP rejected", () =>
        {
            var path = Path.Combine(Work, "animated.webp");
            using var frames = new MagickImageCollection();
            frames.Add(new MagickImage(MagickColors.Red, 20, 20) { AnimationDelay = 10 });
            frames.Add(new MagickImage(MagickColors.Blue, 20, 20) { AnimationDelay = 10 });
            frames.Write(path, MagickFormat.WebP);
            ExpectSyncFailure(() => ImageCodec.Inspect(path));
            return Task.FromResult("multi-frame input never silently flattened");
        });
        await CheckAsync("EXIF orientation", async () =>
        {
            var path = Path.Combine(Work, "orientation.jpg");
            using (var image = new MagickImage(MagickColors.Orange, 24, 12))
            {
                var exif = new ExifProfile(); exif.SetValue(ExifTag.Orientation, (ushort)6);
                image.SetProfile(exif); image.Orientation = OrientationType.RightTop; image.Write(path);
            }
            using var loaded = ImageCodec.Load(path);
            Assert(loaded.Width == 12 && loaded.Height == 24, "EXIF rotation not applied");
            var result = await Run(path, new(2, UpscaleMode.Faithful)); Validate(result, 24, 48);
            return "6 / RightTop orientation applied before scaling";
        });
        await CheckAsync("runtime drive freedom / internal path boundaries", () =>
        {
            ExpectSyncFailure(() => AppPaths.EnsureInside(Path.Combine(AppPaths.Root, "..", "outside.png")));
            ExpectSyncFailure(() => AppPaths.EnsureTemporary(Path.Combine(AppPaths.Temp, "..", "outside.png")));
            Assert(AppPaths.Temp == Environment.GetEnvironmentVariable("IMAGEUPSCALER_TEMP"), "wrong temporary path");
            Assert(AppPaths.EnsureWritable(@"C:\Portable\output\image.png") == @"C:\Portable\output\image.png", "runtime output wrongly limited to F:");
            return Task.FromResult("runtime permits any output drive (read-only check), internal paths stay in their designated roots");
        });
        await CheckAsync("4× intermediate pixel limit", async () =>
        {
            var path = Path.Combine(Work, "large-header.png");
            using (var image = new MagickImage(MagickColors.White, 2000, 2000)) image.Write(path);
            await ExpectFailure(() => Run(path, new(2, UpscaleMode.Photo)));
            // 1000x800 fits a 4x AI frame (12.8M) but its final 8x frame would be 51.2M pixels.
            var eightfold = Path.Combine(Work, "eightfold-limit.png");
            using (var image = new MagickImage(MagickColors.White, 1000, 800)) image.Write(eightfold);
            await ExpectFailure(() => Run(eightfold, new(8, UpscaleMode.Faithful)));
            return "64M intermediate pixels rejected even for requested 2×; 8× limited by its final frame";
        });
        await CheckAsync("pre-cancelled job", async () =>
        {
            using var cancel = new CancellationTokenSource(); cancel.Cancel();
            try { await UpscalePipeline.RunAsync(opaque, new(4, OutputDirectory: Output), null, cancel.Token); throw new InvalidOperationException("cancellation ignored"); }
            catch (OperationCanceledException) { }
            return "does not start inference or publish output";
        });
        await CheckAsync("isolated Vulkan probe finds a GPU / forced off", async () =>
        {
            var status = await VulkanProbe.DetectAsync(default);
            Assert(status.Support == VulkanSupport.Available && status.Devices.Length > 0, $"probe: {status.Support} {status.Detail}");
            Environment.SetEnvironmentVariable("IMAGEUPSCALER_VULKAN", "off");
            try { Assert((await VulkanProbe.DetectAsync(default)).BlocksAi, "forced no-Vulkan mode did not block AI"); }
            finally { Environment.SetEnvironmentVariable("IMAGEUPSCALER_VULKAN", null); }
            return string.Join(", ", status.Devices);
        });
        foreach (var mode in new[] { UpscaleMode.Photo, UpscaleMode.Illustration })
        {
            await CheckAsync("real Vulkan AI " + mode, async () =>
            {
                var result = await Run(opaque, new(4, mode)); Validate(result, 384, 288);
                var faithful = await Run(opaque, new(4, UpscaleMode.Faithful));
                using var a = ImageCodec.Load(result.Path); using var b = ImageCodec.Load(faithful.Path);
                var neural = Pixels(a); var classic = Pixels(b);
                var delta = neural.Zip(classic, (x, y) => Math.Abs(x - y)).Average();
                Assert(delta > .1, "AI output indistinguishable from a resize");
                Assert(neural.Where((_, i) => i % 4 != 3).Average(v => v) > 20, "black/corrupt output");
                using var source = ImageCodec.Load(opaque);
                var integrity = OutputIntegrity.Validate(source, a);
                Assert(integrity.ColorError < .12 && integrity.NeighborNoise < .08, "AI introduced color noise or changed structure");
                Assert(Path.GetFileName(result.Path).Contains("-" + new UpscaleSettings(Mode: mode).OutputTag + "-4x"), "AI mode output tag missing");
                return $"{result.Engine}; MAE versus Lanczos {delta:0.000}; color error {integrity.ColorError:0.000}; neighbor noise {integrity.NeighborNoise:0.000}; {result.Elapsed.TotalSeconds:0.00}s";
            });
        }
        await CheckAsync("AI 2× + 4× + 8× (2× then 4×) and alpha", async () =>
        {
            foreach (var scale in new[] { 2, 4, 8 })
            {
                var result = await Run(transparent, new(scale, UpscaleMode.Photo)); Validate(result, (uint)(32 * scale), (uint)(24 * scale));
                using var image = ImageCodec.Load(result.Path); var data = Pixels(image);
                Assert(image.HasAlpha && data[3] == 0, "AI lost alpha");
                Assert(data.Where((_, i) => i % 4 == 3).Any(v => v > 0 && v < 255), "AI lost fractional alpha");
            }
            return "native 4× inference, 8× as the 2× step then the 4× step, alpha restored separately";
        });
        await CheckAsync("gross RGB inference noise rejected", () =>
        {
            using var source = ImageCodec.Load(opaque);
            var noise = new byte[384 * 288 * 3]; new Random(721).NextBytes(noise);
            using var corrupt = new MagickImage(noise, new PixelReadSettings(384, 288, StorageType.Char, PixelMapping.RGB));
            ExpectSyncFailure(() => OutputIntegrity.Validate(source, corrupt));
            return Task.FromResult("structured-source versus random RGB corruption rejected before encoding");
        });
        await CheckAsync("mid-inference cancellation and cleanup", async () =>
        {
            var path = Path.Combine(Work, "cancel.png");
            using (var image = new MagickImage(MagickColors.Teal, 768, 768)) image.Write(path);
            using var cancellation = new CancellationTokenSource();
            var progress = new InlineProgress(p => { if (p.Fraction > .16) cancellation.Cancel(); });
            var previous = Directory.GetFiles(Output).Length;
            cancellation.CancelAfter(TimeSpan.FromSeconds(8));
            try { await UpscalePipeline.RunAsync(path, new(4, OutputDirectory: Output), progress, cancellation.Token); throw new InvalidOperationException("inference finished without cancellation"); }
            catch (OperationCanceledException) { }
            Assert(Directory.GetFiles(Output).Length == previous, "partial output published");
            Assert(Directory.GetDirectories(AppPaths.Temp, "job-*").Length == 0, "job workspace leaked");
            Assert(!Process.GetProcessesByName("realesrgan-ncnn-vulkan").Any(), "neural process still running");
            return "child process terminated; no final output or job-* leak";
        });
        await CheckAsync("owned output copy failure / cancellation / collisions", () => ReviewRegressionTests.OutputFailuresAsync(Path.Combine(Work, "commit-failures")));
        await CheckAsync("long source name retains model tag and duplicate suffix", async () =>
        {
            var source = Path.Combine(Work, new string('n', 245) + ".png"); File.Copy(opaque, source, true);
            var first = await Run(source, new(2, UpscaleMode.Faithful));
            var second = await Run(source, new(2, UpscaleMode.Faithful));
            Validate(first, 192, 144); Validate(second, 192, 144);
            Assert(Path.GetFileName(first.Path).Length <= 255 && first.Path != second.Path && Path.GetFileName(second.Path).Contains("-faithful-2x-"), "long name lost tag, numbering, or exceeded filesystem limit");
            return "249-character source name saves successfully twice with the model/scale tag";
        });
        await CheckAsync("preview result failure releases original", () => Task.FromResult(ReviewRegressionTests.PreviewFailure()));
        await CheckAsync("temporary root cleanup refused", () => Task.FromResult(ReviewRegressionTests.TemporaryRootGuard(Work)));
        await CheckAsync("decoded working frame pixel and side limits", () => Task.FromResult(ReviewRegressionTests.DecodedSizeLimit()));
        var summary = new
        {
            Date = DateTime.UtcNow, Platform = Environment.OSVersion.ToString(), Runtime = Environment.Version.ToString(),
            Root = AppPaths.Root, TemporaryRoot = AppPaths.Temp, Passed = checks.Count(c => c.Passed), Failed = checks.Count(c => !c.Passed), Checks = checks
        };
        Directory.CreateDirectory(Path.GetDirectoryName(report)!);
        File.WriteAllText(report, JsonSerializer.Serialize(summary, new JsonSerializerOptions { WriteIndented = true }));
        return checks.All(c => c.Passed) ? 0 : 1;
    }

    private static Task<UpscaleResult> Run(string input, UpscaleSettings options) => UpscalePipeline.RunAsync(input, options with { OutputDirectory = Output }, null, CancellationToken.None);
    private static byte[] Pixels(MagickImage image) { using var pixels = image.GetPixels(); return pixels.ToByteArray(PixelMapping.RGBA)!; }
    private static void Validate(UpscaleResult result, uint width, uint height)
    {
        using var output = ImageCodec.Load(result.Path);
        Assert(output.Width == width && output.Height == height && new FileInfo(result.Path).Length > 0, "invalid output dimensions/file");
    }
    private static void Assert(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private static void ExpectSyncFailure(Action action) { var failed = false; try { action(); } catch { failed = true; } Assert(failed, "unsafe operation accepted"); }
    private static async Task ExpectFailure(Func<Task<UpscaleResult>> action)
    {
        var failed = false; try { await action(); } catch (Exception ex) when (ex is not OperationCanceledException) { failed = true; }
        Assert(failed, "invalid input accepted");
    }
    private static async Task CheckAsync(string name, Func<Task<string>> action)
    {
        var time = Stopwatch.StartNew();
        try { var detail = await action(); checks.Add(new(name, true, time.Elapsed.TotalSeconds, detail)); }
        catch (Exception ex) { checks.Add(new(name, false, time.Elapsed.TotalSeconds, ex.ToString())); }
        File.WriteAllText(Path.Combine(Work, "progress.json"), JsonSerializer.Serialize(checks, new JsonSerializerOptions { WriteIndented = true }));
    }
    private sealed class InlineProgress(Action<UpscaleProgress> action) : IProgress<UpscaleProgress> { public void Report(UpscaleProgress value) => action(value); }
}
