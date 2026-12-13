using ImageUpscaler.Core;
using ImageUpscaler.Imaging;
using ImageUpscaler.Testing;
using ImageUpscaler.Updates;

namespace ImageUpscaler.UI;

public sealed partial class MainWindow
{
    private async Task RunReviewUiTestsAsync(Func<string, Func<Task>, Task> check, Action<bool, string> assert, string work)
    {
        await check("small high-DPI working areas retain all settings", () =>
        {
            foreach (var area in new[] { new Size(1920, 1040), new Size(1366, 728), new Size(1024, 600) })
            {
                var scale = WindowLayout.Scale(1.5f, area);
                var minimum = WindowLayout.Minimum(scale); var preferred = WindowLayout.Preferred(scale, area);
                assert(minimum.Width <= area.Width && minimum.Height <= area.Height && preferred.Width <= area.Width && preferred.Height <= area.Height, "window exceeds work area");
                SaveScreenshot(Path.Combine(AppPaths.Root, "tools", "reports", "ui-screen-fit.png"), preferred.Width, preferred.Height, scale);
                var destination = hits.First(h => h.Id == "destination").Bounds;
                assert(destination.Bottom < hits.First(h => h.Id == "start").Bounds.Top && destination.Top > hits.First(h => h.Id == "format-PNG").Bounds.Bottom, "save destination missing or overlaps controls");
            }
            RenderCurrent(); return Task.CompletedTask;
        });
        await check("relative path dedup / failed enumerator resets loading", async () =>
        {
            RemoveJobs(jobs.ToArray());
            var source = Path.Combine(work, "Review sample.png"); Fixtures.CreateOpaque(source);
            await AddFilesAsync([source, Path.GetRelativePath(Environment.CurrentDirectory, source)]);
            assert(jobs.Count == 1, "relative and absolute paths created duplicate cards");
            await AddFilesAsync(FailingPaths());
            assert(!loading && noticeError, "enumeration failure left importer busy");
        });
        await check("late preview failure cannot overwrite current selection", async () =>
        {
            var source = Path.Combine(work, "Review second.png"); Fixtures.CreateOpaque(source);
            await AddFilesAsync([source]);
            var originalLoader = previewLoader;
            using var release = new ManualResetEventSlim();
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            previewLoader = (path, output) =>
            {
                if (path == jobs[0].Path) { entered.TrySetResult(); if (!release.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException(); throw new IOException("stale selection error"); }
                return PreviewImages.Load(path, output);
            };
            Task? old = null;
            try
            {
                old = SelectAsync(jobs[0]); await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
                var recent = SelectAsync(jobs[1]); SetNotice("current preview ready"); release.Set(); await Task.WhenAll(old, recent);
                assert(selected == jobs[1] && before is not null && notice == "current preview ready" && !noticeError, "stale preview changed the latest selection");
            }
            finally { release.Set(); if (old is not null) await old; previewLoader = originalLoader; }
        });
        await check("failed rerun clears old result and late progress", async () =>
        {
            settings = new(2, UpscaleMode.Faithful, OutputDirectory: Path.Combine(work, "output"));
            await StartBatchAsync();
            assert(jobs.All(j => j.Result is not null), "setup batch failed");
            var kept = jobs[0].Result!.Path;
            File.WriteAllText(jobs[0].Path, "corrupt source on rerun");
            await StartBatchAsync(); await Task.Delay(100);
            assert(jobs[0].Status == JobStatus.Failed && jobs[0].Result is null && File.Exists(kept), "failed rerun exposed old result or deleted a saved file");
            assert(noticeError && notice.Contains(T("실패", "failed")), "late progress overwrote failure summary");
            await SelectAsync(jobs[0]); assert(after is null, "failed rerun still showed previous result");
        });
        await check("update workspace preparation failure restores controls", async () =>
        {
            var oldExe = Environment.GetEnvironmentVariable("IMAGEUPSCALER_EXE");
            var oldWorkspace = updateWorkspace;
            var oldPending = pendingUpdate;
            try
            {
                Environment.SetEnvironmentVariable("IMAGEUPSCALER_EXE", Path.Combine(AppPaths.Root, ReleaseInfo.AssetName));
                var release = new ReleaseInfo("v" + ReleaseInfo.CurrentVersion, "unused", 2048, new string('a', 64), "unused");
                pendingUpdate = release;
                updateWorkspace = () => throw new IOException("simulated workspace permission failure");
                await InstallUpdateAsync();
                assert(!installingUpdate && Enabled && noticeError && pendingUpdate is null, "update failure retained busy / retry state");
                pendingUpdate = release;
                updateWorkspace = () => throw new OperationCanceledException();
                await InstallUpdateAsync();
                assert(!installingUpdate && Enabled && pendingUpdate is null, "cancelled update can restart after batch");
            }
            finally { updateWorkspace = oldWorkspace; pendingUpdate = oldPending; Environment.SetEnvironmentVariable("IMAGEUPSCALER_EXE", oldExe); }
        });
        await check("capture loss clears dragging / initial reverse Tab", () =>
        {
            dragSplit = true; ClearPressed(); assert(!dragSplit && !dragPan, "comparison continued dragging after capture loss");
            focused = null; RenderCurrent(); Keyboard(this, new KeyEventArgs(Keys.Shift | Keys.Tab));
            assert(focused == hits.Last(h => h.Enabled).Id, "initial reverse Tab skipped the last control");
            focused = null; focusVisible = false;
            using var hidden = new MainWindow(false); hidden.Dispose(); hidden.Dispose();
            assert(hidden.resourcesDisposed && !hidden.timer.Enabled, "unshown window retained drawing/timer resources");
            return Task.CompletedTask;
        });
        RemoveJobs(jobs.ToArray()); RenderCurrent();
    }

    private static IEnumerable<string> FailingPaths() { yield return "missing.png"; throw new IOException("failed file enumeration"); }
}
