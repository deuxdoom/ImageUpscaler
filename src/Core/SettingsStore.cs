using System.Text.Json;
using System.Text.Json.Serialization;

namespace ImageUpscaler.Core;

// Screen pixels of the normal (not maximized) window; null until the first exit, so the first run starts centered.
public sealed record WindowPlacement(int X, int Y, int Width, int Height, bool Maximized = false);

public sealed record AppPreferences(UpscaleSettings Upscaling, bool CheckUpdates = true, bool AutoInstallUpdates = true, WindowPlacement? Window = null)
{
    public static AppPreferences Default => new(new UpscaleSettings());
}

public static class SettingsStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };
    public static string FilePath => AppPaths.EnsureWritable(Path.Combine(AppPaths.Bin, "settings.json"));
    public static AppPreferences Read()
    {
        try
        {
            if (!File.Exists(FilePath)) return AppPreferences.Default;
            if (new FileInfo(FilePath).Length > 65536) return AppPreferences.Default;
            var value = JsonSerializer.Deserialize<AppPreferences>(File.ReadAllText(FilePath), Options);
            if (value?.Upscaling is null) return AppPreferences.Default;
            value.Upscaling.Validate();
            return value;
        }
        catch (Exception ex) when (ex is IOException or JsonException or ArgumentException or UnauthorizedAccessException)
        { return AppPreferences.Default; }
    }
    public static void Save(AppPreferences value)
    {
        value.Upscaling.Validate();
        Directory.CreateDirectory(AppPaths.EnsureWritable(AppPaths.Bin));
        var stage = AppPaths.EnsureWritable(Path.Combine(AppPaths.Bin, "settings-" + Guid.NewGuid().ToString("N") + ".tmp"));
        try { File.WriteAllText(stage, JsonSerializer.Serialize(value, Options)); File.Move(stage, FilePath, true); }
        finally { if (File.Exists(stage)) File.Delete(stage); }
    }
}
