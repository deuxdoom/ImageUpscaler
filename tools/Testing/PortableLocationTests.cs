using System.Text.Json;
using ImageUpscaler.Core;
using ImageUpscaler.Engine;
using ImageUpscaler.Imaging;

namespace ImageUpscaler.Testing;

public static class PortableLocationTests
{
    public static async Task<int> RunAsync()
    {
        var checks = new List<object>(); var passed = 0; var failed = 0;
        async Task Check(string name, Func<Task> action)
        {
            try { await action(); checks.Add(new { Name = name, Passed = true }); passed++; }
            catch (Exception ex) { checks.Add(new { Name = name, Passed = false, Detail = ex.ToString() }); failed++; }
        }
        void Assert(bool condition, string message) { if (!condition) throw new IOException(message); }
        var input = Path.Combine(AppPaths.Temp, "portable-transparent.png");
        await Check("mapped drive launch and adjacent bin", () =>
        {
            var exe = Environment.GetEnvironmentVariable("IMAGEUPSCALER_EXE")!;
            Assert(Path.GetPathRoot(exe) == Environment.GetEnvironmentVariable("IMAGEUPSCALER_TEST_DRIVE"), "mapped drive not used");
            Assert(AppPaths.Root == Path.TrimEndingDirectorySeparator(Path.GetDirectoryName(exe)!), "root differs from executable folder");
            Assert(AppPaths.Bin == Path.Combine(AppPaths.Root, "bin") && AppPaths.Temp == Path.Combine(AppPaths.Bin, "temp"), "bin is not beside exe");
            return Task.CompletedTask;
        });
        await Check("transparent upscale uses bin/temp", async () =>
        {
            Fixtures.CreateAlpha(input);
            var result = await UpscalePipeline.RunAsync(input, new(2, UpscaleMode.Faithful), null, default);
            using var decoded = ImageCodec.Load(result.Path);
            Assert(decoded.HasAlpha && decoded.Width == 64 && decoded.Height == 48, "transparent result invalid");
            Assert(Directory.GetDirectories(AppPaths.Temp, "job-*").Length == 0, "upscale temporary job leaked");
        });
        await Check("settings round-trip in adjacent bin", () =>
        {
            var settings = new AppPreferences(new(8, UpscaleMode.Illustration, ExportFormat.WebP), false, false);
            SettingsStore.Save(settings);
            Assert(SettingsStore.FilePath == Path.Combine(AppPaths.Bin, "settings.json"), "settings path misplaced");
            Assert(SettingsStore.Read() == settings, "preferences not persisted");
            return Task.CompletedTask;
        });
        await Check("malformed settings recover to defaults", () =>
        {
            File.WriteAllText(SettingsStore.FilePath, "invalid json");
            Assert(SettingsStore.Read() == AppPreferences.Default, "malformed settings crash");
            return Task.CompletedTask;
        });
        File.WriteAllText(Path.Combine(AppPaths.Root, "verification-location.json"), JsonSerializer.Serialize(new { Date = DateTime.UtcNow, Root = AppPaths.Root, Bin = AppPaths.Bin, Temp = AppPaths.Temp, Passed = passed, Failed = failed, Checks = checks }, new JsonSerializerOptions { WriteIndented = true }));
        return failed == 0 ? 0 : 1;
    }
}
