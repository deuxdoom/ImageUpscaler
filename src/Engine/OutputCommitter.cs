using ImageUpscaler.Core;

namespace ImageUpscaler.Engine;

internal static class OutputCommitter
{
    public static string MakeStem(string input, UpscaleSettings settings)
    {
        var tag = $"-{settings.OutputTag}-{settings.Scale}x";
        var name = Path.GetFileNameWithoutExtension(input);
        // Windows limits a component to 255 UTF-16 units. Reserve the tag, extension and -10000 suffix.
        var limit = 255 - tag.Length - settings.Extension.Length - 6;
        if (name.Length > limit)
        {
            name = name[..limit];
            if (char.IsHighSurrogate(name[^1])) name = name[..^1];
        }
        return name + tag;
    }

    // CreateNew establishes ownership before copying, including across volumes. Never delete a collision.
    public static async Task<string> CopyAsync(Stream source, string directory, string stem, string extension, CancellationToken token)
    {
        for (var suffix = 0; suffix < 10000; suffix++)
        {
            token.ThrowIfCancellationRequested();
            var path = AppPaths.EnsureWritable(Path.Combine(directory, stem + (suffix == 0 ? "" : $"-{suffix + 1}") + extension));
            FileStream output;
            try { output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 131072, true); }
            catch (IOException) when (File.Exists(path) || Directory.Exists(path)) { continue; }
            await CopyOwnedAsync(source, output, path, token);
            return path;
        }
        throw new IOException(T("사용 가능한 출력 파일 이름을 찾을 수 없습니다.", "No free output file name was found."));
    }

    public static Task CopyNewAsync(Stream source, string path, CancellationToken token)
    {
        path = AppPaths.EnsureWritable(path);
        token.ThrowIfCancellationRequested();
        var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 131072, true);
        return CopyOwnedAsync(source, output, path, token);
    }

    private static async Task CopyOwnedAsync(Stream source, FileStream output, string path, CancellationToken token)
    {
        try
        {
            await using (output)
            {
                await source.CopyToAsync(output, token);
                await output.FlushAsync(token);
                token.ThrowIfCancellationRequested();
            }
        }
        catch
        {
            File.Delete(path);
            throw;
        }
    }
}
