using ImageUpscaler.Core;
using ImageUpscaler.Imaging;
using ImageUpscaler.Platform;
using ImageUpscaler.UI;
using ImageUpscaler.Updates;

namespace ImageUpscaler;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == VulkanProbe.ProbeArgument) return VulkanProbe.Run();
        try
        {
            AppPaths.Initialize();
            // Normal launches share one window per program folder; tools and tests always pass arguments.
            using var instance = args.Length == 0 ? SingleInstance.Acquire() : null;
            if (args.Length == 0 && instance is null) { SingleInstance.ShowExisting(); return 0; }
            ImageCodec.Initialize();
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (args.Length == 1 && args[0] is "--render-ui" or "--update-helper" or "--build-web-sample" ||
                args.Length is 1 or 2 && args[0] == "--quality-test") throw new ArgumentException("Missing command arguments.");
            if (args.Length > 0 && args[0] == "--build-assets") { Testing.BrandAssets.Generate(); return 0; }
            if (args.Length > 0 && args[0] == "--build-hero-sample") return Testing.WebSampleAssets.GenerateHeroAsync().GetAwaiter().GetResult();
            if (args.Length > 1 && args[0] == "--build-web-sample") return Testing.WebSampleAssets.GenerateAsync(args[1]).GetAwaiter().GetResult();
            if (args.Length > 0 && args[0] == "--self-test") return Testing.SelfTests.RunAsync(args.Skip(1).ToArray()).GetAwaiter().GetResult();
            if (args.Length > 0 && args[0] == "--updater-test") return Testing.UpdateTests.RunAsync(args.Skip(1).ToArray()).GetAwaiter().GetResult();
            if (args.Length > 0 && args[0] == "--portable-smoke") return Testing.PortableLocationTests.RunAsync().GetAwaiter().GetResult();
            if (args.Length > 2 && args[0] == "--quality-test") return Testing.QualityRegressionTests.RunAsync(args[1], args[2], args.Length > 3 ? args[3] : null).GetAwaiter().GetResult();
            if (args.Length > 1 && args[0] == "--update-helper")
            {
                var plan = UpdatePlan.Read(args[1]);
                using var updater = new UpdateWindow(plan.Tag);
                if (Environment.GetEnvironmentVariable("IMAGEUPSCALER_UPDATE_TEST") == "1") { updater.Opacity = 0; updater.ShowInTaskbar = false; }
                updater.Shown += async (_, _) => await updater.RunHelperAsync(plan);
                Application.Run(updater); return updater.Result;
            }
            var updateTest = Environment.GetEnvironmentVariable("IMAGEUPSCALER_UPDATE_TEST") == "1";
            using var window = new MainWindow(args.Length == 0 && !updateTest);
            if (updateTest && args.Length == 0)
            {
                window.Opacity = 0; window.ShowInTaskbar = false;
                window.Shown += async (_, _) => { await Task.Delay(9000); window.CloseWithoutPrompt(); };
            }
            if (args.Length > 0 && args[0] == "--ui-smoke")
            {
                var result = 1;
                window.ShowInTaskbar = false; window.Opacity = 0;
                window.Shown += async (_, _) =>
                {
                    try { result = await window.RunUiTestsAsync(args.Length > 1 ? args[1] : Path.Combine(AppPaths.Root, "tools", "reports", "verification-ui.json")); }
                    finally { window.CloseWithoutPrompt(); }
                };
                Application.Run(window); return result;
            }
            if (args.Length > 0 && args[0] == "--render-ui")
            {
                var output = AppPaths.EnsureInside(args[1]);
                window.ShowInTaskbar = false; window.Opacity = 0;
                window.Shown += async (_, _) => { try { if (args.Length > 2) await window.AddFilesAsync(args.Skip(2)); window.SaveScreenshot(output); } finally { window.CloseWithoutPrompt(); } };
                Application.Run(window); return 0;
            }
            Application.Run(window);
            return 0;
        }
        catch (Exception ex)
        {
            if (args.Length == 0) MessageBox.Show(ex.Message, "ImageUpscaler", MessageBoxButtons.OK, MessageBoxIcon.Error);
            else if (!string.IsNullOrEmpty(AppPaths.Temp))
            {
                try { File.WriteAllText(AppPaths.EnsureTemporary(Path.Combine(AppPaths.Temp, "fatal-error.txt")), ex.ToString()); }
                catch (Exception logError) when (logError is IOException or UnauthorizedAccessException) { }
            }
            return 1;
        }
    }
}
