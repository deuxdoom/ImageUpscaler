namespace ImageUpscaler.Core;

public static class AppPaths
{
    public static string Root { get; private set; } = "";
    public static string Temp { get; private set; } = "";
    public static string Assets => Path.Combine(AppContext.BaseDirectory, "assets");
    public static string Vendor => Path.Combine(AppContext.BaseDirectory, "vendor", "realesrgan");
    public static string Output => Path.Combine(Root, "output");
    public static string Bin => Path.GetFullPath(Environment.GetEnvironmentVariable("IMAGEUPSCALER_STATE") ?? Path.Combine(Root, "bin"));

    public static void Initialize()
    {
        var specified = Environment.GetEnvironmentVariable("IMAGEUPSCALER_ROOT");
        Root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(specified ?? AppContext.BaseDirectory));
        EnsureInside(Root);
        Temp = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Environment.GetEnvironmentVariable("IMAGEUPSCALER_TEMP") ?? Path.Combine(Bin, "temp")));
        EnsureTemporary(Temp);
        Directory.CreateDirectory(Temp);
        foreach (var key in new[] { "TEMP", "TMP", "TMPDIR", "MAGICK_TEMPORARY_PATH" })
            Environment.SetEnvironmentVariable(key, Temp);
    }

    public static string EnsureInside(string path)
    {
        var full = Path.GetFullPath(path);
        if (!full.Equals(Root, StringComparison.OrdinalIgnoreCase) &&
            !full.StartsWith(Path.EndsInDirectorySeparator(Root) ? Root : Root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new IOException(T("이 파일은 프로그램 폴더 안에 있어야 합니다.", "This file must be inside the program folder."));
        RejectLinks(full);
        return full;
    }

    public static string EnsureTemporary(string path)
    {
        var full = Path.GetFullPath(path);
        var temporaryRoot = Temp;
        if (!full.Equals(temporaryRoot, StringComparison.OrdinalIgnoreCase) &&
            !full.StartsWith(Path.EndsInDirectorySeparator(temporaryRoot) ? temporaryRoot : temporaryRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new IOException(T("임시 파일 경로가 지정된 작업 폴더를 벗어났습니다.", "The temporary file path left the working folder."));
        RejectLinks(full);
        return full;
    }

    private static void RejectLinks(string full)
    {
        // A junction could otherwise redirect a write outside the chosen directory.
        var current = full;
        while (!string.IsNullOrEmpty(current))
        {
            if ((Directory.Exists(current) || File.Exists(current)) &&
                (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new IOException(T("링크 또는 junction 경로에는 저장할 수 없습니다.", "Cannot save to a link or junction path."));
            current = Path.GetDirectoryName(current);
        }
    }

    public static string EnsureWritable(string path)
    {
        var full = Path.GetFullPath(path);
        RejectLinks(full);
        return full;
    }

    public static string NewWorkspace()
    {
        var path = EnsureTemporary(Path.Combine(Temp, "job-" + Guid.NewGuid().ToString("N")));
        Directory.CreateDirectory(path);
        return path;
    }

    public static void RemoveWorkspace(string path)
    {
        try
        {
            var full = Path.TrimEndingDirectorySeparator(EnsureTemporary(path));
            if (Path.GetRelativePath(Temp, full) != "." && Directory.Exists(full)) Directory.Delete(full, true);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
