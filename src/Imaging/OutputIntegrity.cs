using ImageMagick;

namespace ImageUpscaler.Imaging;

public sealed record IntegrityMetrics(double ColorError, double NeighborNoise);

public static class OutputIntegrity
{
    // Detect gross inference corruption; this is not a perceptual quality ranking.
    public static IntegrityMetrics Measure(MagickImage original, MagickImage output)
    {
        using var smallSource = (MagickImage)original.Clone();
        using var smallOutput = (MagickImage)output.Clone();
        var width = Math.Min(original.Width, 256U);
        var height = Math.Max(1U, (uint)Math.Round(original.Height * (double)width / original.Width));
        smallSource.FilterType = smallOutput.FilterType = FilterType.Triangle;
        smallSource.Resize(width, height); smallOutput.Resize(width, height);
        using var sourcePixels = smallSource.GetPixels(); using var outputPixels = smallOutput.GetPixels();
        var a = sourcePixels.ToByteArray(PixelMapping.RGBA)!;
        var b = outputPixels.ToByteArray(PixelMapping.RGBA)!;
        double error = 0, weight = 0;
        for (var i = 0; i < a.Length; i += 4)
        {
            var alpha = a[i + 3] / 255.0;
            for (var channel = 0; channel < 3; channel++) error += Math.Abs(a[i + channel] - b[i + channel]) * alpha;
            weight += alpha * 3;
        }
        // Sample full-resolution neighboring pixels, so checker-like RGB noise is not averaged away.
        using var texture = (MagickImage)output.Clone();
        var cropWidth = Math.Min(512U, output.Width); var cropHeight = Math.Min(512U, output.Height);
        texture.Crop(new MagickGeometry((int)((output.Width - cropWidth) / 2), (int)((output.Height - cropHeight) / 2), cropWidth, cropHeight)); texture.ResetPage();
        using var texturePixels = texture.GetPixels(); var data = texturePixels.ToByteArray(PixelMapping.RGBA)!;
        double noise = 0; long comparisons = 0;
        for (var y = 0; y < cropHeight; y++)
            for (var x = 0; x + 1 < cropWidth; x++)
            {
                var i = checked((int)((y * cropWidth + x) * 4));
                for (var c = 0; c < 3; c++) { noise += Math.Abs(data[i + c] - data[i + 4 + c]); comparisons++; }
            }
        return new(error / Math.Max(weight, 1) / 255, noise / Math.Max(comparisons, 1) / 255);
    }

    public static IntegrityMetrics Validate(MagickImage original, MagickImage output)
    {
        var metrics = Measure(original, output);
        if (metrics.ColorError > .28 || metrics.ColorError > .10 && metrics.NeighborNoise > .20)
            throw new IOException(T("AI 출력에서 비정상적인 색상·구조 손상을 감지했습니다. 결과를 저장하지 않았습니다. 일러스트 AI 또는 원본 보존 모드를 선택해 주세요.", "Abnormal color or structure damage was found in the AI output, so it was not saved. Try Illustration AI or Faithful mode."));
        return metrics;
    }
}
