using System.Diagnostics;
using System.Text.Json;
using ImageUpscaler.Core;
using ImageUpscaler.Engine;

namespace ImageUpscaler.Updates;

public static class UpdateTransaction
{
    public static async Task ApplyAsync(UpdatePlan plan, IProgress<UpscaleProgress>? progress,
        Func<UpdatePlan, Task>? launchAndWait = null)
    {
        plan.Validate();
        var lockName = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(plan.Target).ToUpperInvariant())))[..24];
        var lockPath = AppPaths.EnsureTemporary(Path.Combine(AppPaths.Temp, "update-" + lockName + ".lock"));
        using var updateLock = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        var replaced = false; var movedOld = false; var started = false;
        try
        {
            Report(.08, T("다운로드 파일 SHA256 재검증 중", "Re-verifying the downloaded file SHA256"));
            await UpdateClient.VerifyAsync(plan.Download, plan.Size, plan.Hash, CancellationToken.None);
            Report(.23, T("기존 프로그램 종료를 기다리는 중", "Waiting for the current app to close"));
            await WaitForProcessAsync(plan.AppPid); await WaitForProcessAsync(plan.LauncherPid);
            plan.Validate();
            Report(.45, T("검증된 새 파일로 교체하는 중", "Replacing with the verified new file"));
            await MoveWithRetryAsync(plan.Target, plan.Backup); movedOld = true;
            await using (var source = File.OpenRead(plan.Download)) await OutputCommitter.CopyNewAsync(source, plan.Target, CancellationToken.None);
            replaced = true;
            await UpdateClient.VerifyAsync(plan.Target, plan.Size, plan.Hash, CancellationToken.None);
            Report(.7, T("새 프로그램을 시작하는 중", "Starting the new version"));
            await (launchAndWait is null ? LaunchAndWaitAsync(plan) : launchAndWait(plan));
            started = true;
            Report(.95, T("시작 확인 완료 · 기존 파일 정리 중", "Start confirmed · cleaning up the old file"));
            try { File.Delete(plan.Backup); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } // The new app retries workspace cleanup after the helper exits.
            movedOld = false;
            Report(1, T("업데이트 완료 · 새 프로그램이 실행되었습니다.", "Update complete · the new version is running."));
            WriteStatus(plan, "complete", null);
        }
        catch (Exception ex)
        {
            if (movedOld && !started)
            {
                try
                {
                    if (replaced && File.Exists(plan.Target)) File.Move(plan.Target, Path.Combine(plan.Workspace, "failed.exe"));
                    File.Move(plan.Backup, plan.Target); movedOld = false;
                }
                catch (Exception rollback) { WriteStatus(plan, "recovery-required", ex.Message + " / " + rollback.Message); throw new IOException(T("이전 파일 복원에 실패했습니다. 복구 파일: ", "Could not restore the previous file. Recovery file: ") + plan.Backup, rollback); }
            }
            WriteStatus(plan, "failed", ex.Message);
            if (launchAndWait is null && !started && File.Exists(plan.Target))
            {
                await WaitForProcessAsync(plan.AppPid); await WaitForProcessAsync(plan.LauncherPid);
                StartApplication(plan, false).Dispose();
            }
            throw;
        }
        finally
        {
            updateLock.Dispose();
            try { File.Delete(lockPath); } catch (IOException) { }
        }
        void Report(double fraction, string text) => progress?.Report(new(fraction, text));
    }

    private static async Task LaunchAndWaitAsync(UpdatePlan plan)
    {
        if (File.Exists(plan.Ready)) File.Delete(plan.Ready);
        using var process = StartApplication(plan, true);
        var timeout = Stopwatch.StartNew();
        while (timeout.Elapsed < TimeSpan.FromSeconds(60))
        {
            if (File.Exists(plan.Ready)) return;
            if (process.HasExited) throw new IOException(T("새 프로그램이 시작 확인 전에 종료되었습니다.", "The new version exited before its start-up was confirmed."));
            await Task.Delay(100);
        }
        try { process.Kill(true); await process.WaitForExitAsync(); } catch (InvalidOperationException) { }
        throw new IOException(T("새 프로그램 시작 확인 시간이 초과되었습니다.", "Timed out waiting for the new version to start."));
    }

    private static Process StartApplication(UpdatePlan plan, bool handshake)
    {
        var start = new ProcessStartInfo(plan.Target) { UseShellExecute = false, WorkingDirectory = plan.Root };
        start.Environment["IMAGEUPSCALER_ROOT"] = plan.Root;
        start.Environment["IMAGEUPSCALER_UPDATE_WORKSPACE"] = plan.Workspace;
        start.Environment["IMAGEUPSCALER_UPDATE_HELPER_PID"] = Environment.ProcessId.ToString();
        if (handshake) start.Environment["IMAGEUPSCALER_UPDATE_READY"] = plan.Ready;
        else start.Environment.Remove("IMAGEUPSCALER_UPDATE_READY");
        return Process.Start(start) ?? throw new IOException(T("새 프로그램을 실행하지 못했습니다.", "Could not run the new version."));
    }

    private static async Task WaitForProcessAsync(int id)
    {
        if (id <= 0) return;
        if (id == Environment.ProcessId) throw new IOException(T("업데이트 프로세스가 자신을 종료 대상으로 지정했습니다.", "The update process targeted itself for shutdown."));
        try
        {
            using var process = Process.GetProcessById(id);
            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
        }
        catch (ArgumentException) { }
    }

    private static async Task MoveWithRetryAsync(string source, string destination)
    {
        for (var attempt = 0; ; attempt++)
        {
            try { File.Move(source, destination); return; }
            catch (IOException) when (attempt < 30) { await Task.Delay(200); }
        }
    }

    private static void WriteStatus(UpdatePlan plan, string phase, string? error)
    {
        File.WriteAllText(plan.Status, JsonSerializer.Serialize(new { Phase = phase, Error = error, Version = plan.Tag }));
    }

    public static async Task NotifyStartedAndCleanupAsync()
    {
        var workspace = Environment.GetEnvironmentVariable("IMAGEUPSCALER_UPDATE_WORKSPACE");
        var idText = Environment.GetEnvironmentVariable("IMAGEUPSCALER_UPDATE_HELPER_PID");
        if (string.IsNullOrEmpty(workspace) || !int.TryParse(idText, out var id) || id <= 0) return;
        try
        {
            workspace = AppPaths.EnsureTemporary(workspace);
            if (!System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(workspace), "^update-[0-9a-f]{32}$") ||
                !Path.GetDirectoryName(workspace)!.Equals(AppPaths.Temp, StringComparison.OrdinalIgnoreCase)) return;
            var ready = Environment.GetEnvironmentVariable("IMAGEUPSCALER_UPDATE_READY");
            if (!string.IsNullOrEmpty(ready))
            {
                ready = AppPaths.EnsureTemporary(ready);
                if (!ready.Equals(Path.Combine(workspace, "ready.txt"), StringComparison.OrdinalIgnoreCase)) return;
                File.WriteAllText(ready, Environment.ProcessId.ToString());
            }
            await WaitForProcessAsync(id);
            // The helper's parent portable launcher owns helper.exe until it exits.
            for (var i = 0; i < 40 && Directory.Exists(workspace); i++)
            {
                AppPaths.RemoveWorkspace(AppPaths.EnsureTemporary(workspace));
                if (Directory.Exists(workspace)) await Task.Delay(250);
            }
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException) { }
    }
}
