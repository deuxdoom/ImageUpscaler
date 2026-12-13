using ImageUpscaler.Core;
using ImageUpscaler.Engine;
using ImageUpscaler.Imaging;
using SkiaSharp;

namespace ImageUpscaler.Testing;

internal static class ReviewRegressionTests
{
    public static async Task<string> OutputFailuresAsync(string directory)
    {
        AppPaths.RemoveWorkspace(directory);
        Directory.CreateDirectory(directory);
        var existing = Path.Combine(directory, "owned.png");
        File.WriteAllText(existing, "existing result");
        foreach (var cancelled in new[] { false, true })
        {
            using var cancel = new CancellationTokenSource();
            using var input = new FailingStream(cancelled ? cancel : null);
            try { await OutputCommitter.CopyAsync(input, directory, "owned", ".png", cancel.Token); throw new InvalidOperationException("copy failure ignored"); }
            catch (Exception ex) when (ex is IOException or OperationCanceledException) { }
            if (File.ReadAllText(existing) != "existing result" || File.Exists(Path.Combine(directory, "owned-2.png")))
                throw new InvalidOperationException("collision changed or partial output retained");
        }
        using var valid = new MemoryStream([1, 2, 3]);
        var saved = await OutputCommitter.CopyAsync(valid, directory, "owned", ".png", default);
        if (saved != Path.Combine(directory, "owned-2.png") || !File.ReadAllBytes(saved).SequenceEqual(new byte[] { 1, 2, 3 }))
            throw new InvalidOperationException("retry used a consumed stream or wrong name");
        return "mid-copy IO failure and cancellation remove only owned partial output; existing collision preserved and numbered";
    }

    public static string PreviewFailure()
    {
        SKBitmap? original = null;
        try
        {
            using var images = PreviewImages.Load("original", "result", path => path == "original" ? original = new SKBitmap(8, 8) : throw new IOException("missing output"));
            throw new InvalidOperationException("preview failure ignored");
        }
        catch (IOException) { }
        if (original?.Handle != IntPtr.Zero) throw new InvalidOperationException("original bitmap leaked when result decode failed");
        return "failed result decode releases the already decoded original bitmap";
    }

    public static string TemporaryRootGuard(string work)
    {
        var marker = Path.Combine(work, "root-preserved.txt");
        File.WriteAllText(marker, "keep");
        var previous = Environment.GetEnvironmentVariable("IMAGEUPSCALER_TEMP");
        // Exercise aliases on a disposable subtree, never on a developer's actual temporary root.
        var testRoot = Path.Combine(work, "temporary-root");
        try
        {
            Environment.SetEnvironmentVariable("IMAGEUPSCALER_TEMP", testRoot);
            AppPaths.Initialize();
            var sentinel = Path.Combine(testRoot, "sentinel.txt"); File.WriteAllText(sentinel, "keep");
            foreach (var alias in new[] { testRoot, testRoot + "\\", testRoot + "/./", testRoot + "\\child\\..\\" })
            {
                AppPaths.RemoveWorkspace(alias);
                if (!File.Exists(sentinel)) throw new InvalidOperationException("cleanup deleted temporary root");
            }
        }
        finally { Environment.SetEnvironmentVariable("IMAGEUPSCALER_TEMP", previous); AppPaths.Initialize(); }
        if (!File.Exists(marker)) throw new InvalidOperationException("cleanup deleted temporary root");
        var child = Path.Combine(work, "removable"); Directory.CreateDirectory(child);
        AppPaths.RemoveWorkspace(child);
        if (Directory.Exists(child)) throw new InvalidOperationException("owned workspace not removed");
        return "temporary root survives cleanup; owned child workspace still cleans up";
    }

    public static string DecodedSizeLimit()
    {
        foreach (var size in new[] { (2000U, 2000U), (9000U, 1U), (0U, 1U) })
        {
            try { UpscalePipeline.ValidateWorkingSize(size.Item1, size.Item2, new(4)); }
            catch (IOException) { continue; }
            throw new InvalidOperationException("unsafe decoded frame accepted");
        }
        UpscalePipeline.ValidateWorkingSize(100, 100, new(8));
        return "decoded frame recheck enforces pixel and per-side limits before inference";
    }

    private sealed class FailingStream(CancellationTokenSource? cancel) : Stream
    {
        private bool first = true;
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default)
        {
            if (first) { first = false; buffer.Span[..16].Fill(42); return ValueTask.FromResult(16); }
            if (cancel is not null) { cancel.Cancel(); token.ThrowIfCancellationRequested(); }
            throw new IOException("simulated read failure after partial write");
        }
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
