using ImageMagick;

namespace ImageUpscaler.Imaging;

public static class AlphaEdges
{
    // Propagate nearby visible RGB into zero-alpha pixels before neural convolution.
    // This avoids treating a transparent black border as real black image content.
    public static MagickImage CreateColorInput(MagickImage input, CancellationToken token)
    {
        if (!input.HasAlpha)
        {
            var opaque = (MagickImage)input.Clone();
            try { opaque.Alpha(AlphaOption.Off); return opaque; }
            catch { opaque.Dispose(); throw; }
        }
        using var pixels = input.GetPixels();
        var rgba = pixels.ToByteArray(PixelMapping.RGBA)!;
        var width = checked((int)input.Width);
        var height = checked((int)input.Height);
        var count = checked(width * height);
        var distance = new byte[count];
        Array.Fill(distance, byte.MaxValue);
        var queue = new Queue<int>();
        for (var i = 0; i < count; i++)
        {
            if ((i & 65535) == 0) token.ThrowIfCancellationRequested();
            if (rgba[i * 4 + 3] == 0) continue;
            distance[i] = 0;
            var x = i % width;
            if ((x > 0 && rgba[(i - 1) * 4 + 3] == 0) ||
                (x + 1 < width && rgba[(i + 1) * 4 + 3] == 0) ||
                (i >= width && rgba[(i - width) * 4 + 3] == 0) ||
                (i + width < count && rgba[(i + width) * 4 + 3] == 0)) queue.Enqueue(i);
        }
        var processed = 0;
        while (queue.Count > 0)
        {
            var i = queue.Dequeue();
            if ((processed++ & 65535) == 0) token.ThrowIfCancellationRequested();
            if (distance[i] >= 32) continue;
            var x = i % width;
            if (x > 0) Fill(i - 1, i);
            if (x + 1 < width) Fill(i + 1, i);
            if (i >= width) Fill(i - width, i);
            if (i + width < count) Fill(i + width, i);
        }
        for (var i = 0; i < count; i++) rgba[i * 4 + 3] = 255;
        return new MagickImage(rgba, new PixelReadSettings(input.Width, input.Height, StorageType.Char, PixelMapping.RGBA));

        void Fill(int target, int source)
        {
            if (distance[target] != byte.MaxValue) return;
            distance[target] = (byte)(distance[source] + 1);
            Array.Copy(rgba, source * 4, rgba, target * 4, 3);
            queue.Enqueue(target);
        }
    }

    public static MagickImage? Extract(MagickImage input)
    {
        if (!input.HasAlpha) return null;
        var alpha = (MagickImage)input.Clone();
        try { alpha.Alpha(AlphaOption.Extract); return alpha; }
        catch { alpha.Dispose(); throw; }
    }

    public static void Apply(MagickImage output, MagickImage? alpha)
    {
        if (alpha is null) return;
        alpha.FilterType = FilterType.Triangle; // Non-ringing, bounded coverage; never AI hallucinate alpha.
        alpha.Resize(output.Width, output.Height);
        output.Alpha(AlphaOption.Set);
        output.Composite(alpha, CompositeOperator.CopyAlpha);
    }
}
