using System.Diagnostics;
using ImageMagick;
using ImageUpscaler.Core;
using ImageUpscaler.Imaging;

namespace ImageUpscaler.Engine;

public static class UpscalePipeline
{
    public static async Task<UpscaleResult> RunAsync(string input, UpscaleSettings settings,
        IProgress<UpscaleProgress>? progress, CancellationToken token)
    {
        settings.Validate();
        token.ThrowIfCancellationRequested();
        var info = ImageCodec.Inspect(input);
        // 8x is the 2x step followed by the 4x step. The largest working frame is therefore the final
        // 8x image, or for AI 2x/4x the raw 4x inference result.
        ValidateWorkingSize(info.Width, info.Height, settings);
        var timer = Stopwatch.StartNew();
        var workspace = AppPaths.NewWorkspace();
        try
        {
            progress?.Report(new(0.03, T("이미지와 색상 프로필 확인 중", "Checking image and color profile")));
            using var original = ImageCodec.Load(input);
            ValidateWorkingSize(original.Width, original.Height, settings);
            if (original.HasAlpha && settings.Format == ExportFormat.Jpg)
                throw new IOException(T("투명 이미지에는 PNG, WebP 또는 AVIF를 선택해 주세요. JPG는 투명도를 보존할 수 없습니다.", "Choose PNG, WebP or AVIF for transparent images. JPG cannot keep transparency."));
            using var alpha = AlphaEdges.Extract(original);
            token.ThrowIfCancellationRequested();
            using var color = AlphaEdges.CreateColorInput(original, token);
            var steps = settings.Scale == 8 ? new[] { 2, 4 } : new[] { settings.Scale };
            var output = (MagickImage)color.Clone();
            try
            {
                for (var step = 0; step < steps.Length; step++)
                {
                    // AI results are checked against what the step received, weighted by visible alpha.
                    using var reference = step == 0 || !settings.UsesAi ? null : WithAlpha(output, alpha);
                    var next = await EnlargeAsync(output, reference ?? original, steps[step], settings.Mode, workspace, progress, step, steps.Length, token);
                    output.Dispose(); output = next;
                }
            }
            catch { output.Dispose(); throw; }
            using (output)
            {
                token.ThrowIfCancellationRequested();
                progress?.Report(new(0.86, T("크기 조정과 투명도 복원 중", "Resizing and restoring transparency")));
                if (settings.Mode == UpscaleMode.PixelArt && alpha is not null)
                {
                    alpha.FilterType = FilterType.Point;
                    alpha.Resize(output.Width, output.Height);
                }
                AlphaEdges.Apply(output, alpha);
                token.ThrowIfCancellationRequested();
                progress?.Report(new(0.94, T("이미지 저장 및 검증 중", "Saving and verifying the image")));
                var staging = Path.Combine(workspace, "export" + settings.Extension);
                ImageCodec.Export(output, staging, settings);
                token.ThrowIfCancellationRequested();
                var directory = AppPaths.EnsureWritable(settings.OutputDirectory ?? AppPaths.Output);
                Directory.CreateDirectory(directory);
                var stem = OutputCommitter.MakeStem(input, settings);
                await using var stagedFile = File.OpenRead(staging);
                var final = await OutputCommitter.CopyAsync(stagedFile, directory, stem, settings.Extension, token);
                progress?.Report(new(1, T("완료", "Done")));
                var engine = settings.UsesAi ? "Real-ESRGAN / Vulkan" : settings.Mode == UpscaleMode.PixelArt ? "Nearest neighbor" : "Linear-light Lanczos";
                return new(final, output.Width, output.Height, output.HasAlpha, timer.Elapsed, steps.Length > 1 ? engine + " · 2× → 4×" : engine);
            }
        }
        finally { AppPaths.RemoveWorkspace(workspace); }
    }

    // One 2x or 4x step. Both bundled RRDB models infer at 4x; a 2x step reduces that result with Lanczos.
    private static async Task<MagickImage> EnlargeAsync(MagickImage source, MagickImage reference, int scale, UpscaleMode mode,
        string workspace, IProgress<UpscaleProgress>? progress, int step, int steps, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        MagickImage output;
        if (mode is UpscaleMode.Photo or UpscaleMode.Illustration)
        {
            var prepared = Path.Combine(workspace, $"input-{step}.png");
            var inferred = Path.Combine(workspace, $"inferred-{step}.png");
            using (var file = File.Create(prepared)) source.Write(file, MagickFormat.Png);
            var span = 0.67 / steps; var start = 0.16 + span * step;
            progress?.Report(new(start, T("AI 엔진 준비 중", "Preparing the AI engine")));
            await NeuralUpscaler.RunAsync(prepared, inferred, mode, progress, token, start, span);
            output = new MagickImage(inferred);
            try
            {
                if (output.Width != source.Width * 4 || output.Height != source.Height * 4)
                    throw new IOException(T("AI 엔진 출력 크기가 예상과 다릅니다.", "The AI engine output size is unexpected."));
                OutputIntegrity.Validate(reference, output);
            }
            catch { output.Dispose(); throw; }
        }
        else
        {
            output = (MagickImage)source.Clone();
        }
        try
        {
            if (mode is UpscaleMode.Photo or UpscaleMode.Illustration && scale == 4) return output;
            output.FilterType = mode == UpscaleMode.PixelArt ? FilterType.Point : FilterType.Lanczos;
            if (mode == UpscaleMode.Faithful) output.ColorSpace = ColorSpace.RGB;
            output.Resize(source.Width * (uint)scale, source.Height * (uint)scale);
            output.ColorSpace = ColorSpace.sRGB;
            return output;
        }
        catch { output.Dispose(); throw; }
    }

    private static MagickImage WithAlpha(MagickImage color, MagickImage? alpha)
    {
        var image = (MagickImage)color.Clone();
        try
        {
            if (alpha is null) return image;
            using var coverage = (MagickImage)alpha.Clone();
            AlphaEdges.Apply(image, coverage);
            return image;
        }
        catch { image.Dispose(); throw; }
    }

    internal static void ValidateWorkingSize(uint width, uint height, UpscaleSettings settings)
    {
        if (UpscalePreflight.SizeIssue(width, height, settings) is { } issue) throw new IOException(issue);
    }
}
