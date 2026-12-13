using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using ImageUpscaler.Core;
using ImageUpscaler.Updates;

namespace ImageUpscaler.Testing;

public static class PortableIntegration
{
    public static async Task RunAsync(string portable, string site)
    {
        var workspace = AppPaths.EnsureTemporary(Path.Combine(AppPaths.Temp, "update-" + Guid.NewGuid().ToString("N")));
        Directory.CreateDirectory(workspace);
        Process? helper = null; Process? newApp = null;
        try
        {
            var target = Path.Combine(site, ReleaseInfo.AssetName); File.Copy(portable, target, true);
            var download = Path.Combine(workspace, "download.exe"); File.Copy(portable, download);
            var hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(download)));
            var plan = new UpdatePlan(site, target, download, workspace, hash, new FileInfo(download).Length, "v1.0.1", 0, 0);
            plan.Validate();
            var manifest = Path.Combine(workspace, "plan.json"); File.WriteAllText(manifest, JsonSerializer.Serialize(plan));
            var exe = Path.Combine(workspace, "helper.exe"); File.Copy(portable, exe);
            var start = new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = site, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden };
            start.ArgumentList.Add("--update-helper"); start.ArgumentList.Add(manifest);
            start.Environment["IMAGEUPSCALER_ROOT"] = site; start.Environment["IMAGEUPSCALER_UPDATE_TEST"] = "1";
            helper = Process.Start(start)!;
            var deadline = Stopwatch.StartNew();
            while (!File.Exists(plan.Ready) && deadline.Elapsed.TotalSeconds < 60 && !helper.HasExited) await Task.Delay(50);
            if (!File.Exists(plan.Ready)) throw new IOException("portable startup handshake missing");
            var appId = int.Parse(File.ReadAllText(plan.Ready)); newApp = Process.GetProcessById(appId);
            while ((!File.Exists(plan.Status) || !File.ReadAllText(plan.Status).Contains("complete")) && deadline.Elapsed.TotalSeconds < 65 && !helper.HasExited) await Task.Delay(20);
            if (!File.Exists(plan.Status) || !File.ReadAllText(plan.Status).Contains("complete")) throw new IOException("portable update did not commit");
            if (File.Exists(plan.Backup)) throw new IOException("old executable not deleted");
            var countdown = Stopwatch.StartNew();
            await helper.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(20));
            if (helper.ExitCode != 0 || countdown.Elapsed.TotalSeconds < 4.5 || countdown.Elapsed.TotalSeconds > 12) throw new IOException("five-second completion window timing invalid: " + countdown.Elapsed);
            await newApp.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(20));
            var cleanup = Stopwatch.StartNew();
            while (Directory.Exists(workspace) && cleanup.Elapsed.TotalSeconds < 10) await Task.Delay(100);
            if (Directory.Exists(workspace)) throw new IOException("helper workspace leaked after restart");
            if (Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(target))) != hash) throw new IOException("installed portable checksum changed");
        }
        finally
        {
            foreach (var process in new[] { newApp, helper })
            {
                if (process is null) continue;
                if (!process.HasExited) { process.Kill(true); await process.WaitForExitAsync(); }
                process.Dispose();
            }
            AppPaths.RemoveWorkspace(workspace);
        }
    }
}
