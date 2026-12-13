using ImageUpscaler.Core;
using ImageUpscaler.Imaging;
using ImageUpscaler.Testing;
using SkiaSharp;

namespace ImageUpscaler.UI;

public sealed partial class MainWindow
{
    private async Task RunLibraryTestsAsync(Func<string, Func<Task>, Task> check, Action<bool, string> assert, string work)
    {
        var initial = settings;
        var previousScope = batchScope;
        try
        {
            var alpha = Path.Combine(work, "last-transparent.png");
            var first = Path.Combine(work, "one.png");
            Fixtures.CreateAlpha(alpha); Fixtures.CreateOpaque(first);
            settings = new(2, UpscaleMode.Faithful, OutputDirectory: Path.Combine(work, "library-results"));
            batchScope = BatchScope.All;
            await check("imports beyond 500 without dropping the last file; duplicates and failures counted", async () =>
            {
                var inputs = Enumerable.Range(0, 500).Select(n => Path.Combine(work, $"set-{n}.png")).ToList();
                foreach (var input in inputs) File.Copy(first, input, true);
                await AddFilesAsync(inputs.Concat([alpha, first, first, Path.Combine(work, "missing.png")]));
                assert(jobs.Count == 502 && jobs[^2].Info.HasAlpha && noticeError && notice.Contains("502")
                    && notice.Contains(T("중복 1개", "1 duplicates")) && notice.Contains(T("실패 1개", "1 failed")), notice);
            });
            await check("stop import retains the accepted files and unlocks controls", async () =>
            {
                var count = jobs.Count;
                var path = Path.Combine(work, "stop-import.png"); File.Copy(first, path, true);
                var pending = AddFilesAsync([path, Path.Combine(work, "should-not-open.png")]);
                Keyboard(this, new KeyEventArgs(Keys.Escape)); await pending;
                RenderCurrent();
                assert(!loading && jobs.Count == count + 1 && !noticeError && notice.Contains(T("추가 중지", "Import stopped"))
                    && hits.Any(h => h.Id == "add" && h.Enabled), "Esc did not stop at a file boundary");
            });
            await check("problem shortcut scrolls to the blocked card; out-of-scope results remain visible", async () =>
            {
                var blocked = jobs.Single(j => j.Info.HasAlpha);
                settings = settings with { Format = ExportFormat.Jpg };
                ClickTarget("show-problem"); RenderCurrent();
                assert(selected == blocked && hits.Any(h => h.Id == "job-" + jobs.IndexOf(blocked))
                    && noticeError && marked.SetEquals([jobs[0]]), "blocked card is hidden or selection changed");
                ClickTarget("format-PNG"); RenderCurrent();
                assert(!noticeError && hits.All(h => h.Id != "show-problem") && hits.First(h => h.Id == "start").Enabled,
                    "changing JPG to PNG left a stale setting error");
                settings = settings with { Format = ExportFormat.Jpg };
                batchScope = BatchScope.Selected; RenderCurrent();
                assert(TargetIssue(blocked) is null && hits.First(h => h.Id == "start").Enabled, "unselected alpha blocked opaque job");
                settings = settings with { Format = ExportFormat.Png };
                marked.Clear(); marked.Add(blocked); await StartBatchAsync();
                batchScope = BatchScope.Unfinished; settings = settings with { Format = ExportFormat.Jpg };
                RenderCurrent();
                assert(blocked.Status == JobStatus.Done && TargetIssue(blocked) is null && hits.First(h => h.Id == "start").Enabled,
                    "completed alpha incorrectly blocked unfinished JPG");
            });
            await check("keyboard navigates offscreen rows, extends a range and clamps zoomed panning", async () =>
            {
                Keyboard(this, new KeyEventArgs(Keys.End)); RenderCurrent();
                assert(selected == jobs[^1] && scroll > 0 && focused == "job-" + (jobs.Count - 1), "End did not scroll to last card");
                Keyboard(this, new KeyEventArgs(Keys.Shift | Keys.Up)); RenderCurrent();
                assert(marked.SetEquals(jobs.TakeLast(2)), "Shift+Up range incorrect");
                Keyboard(this, new KeyEventArgs(Keys.Home)); RenderCurrent();
                assert(selected == jobs[0] && scroll == 0, "Home did not return to first row");
                Keyboard(this, new KeyEventArgs(Keys.PageDown)); RenderCurrent();
                assert(selected == jobs[visibleRows] && scroll == 1, "page navigation incorrect");
                await SelectAsync(jobs[0]); RenderCurrent();
                zoom = 3; pan = new SKPoint(-1e6f, 1e6f); ClampPan();
                assert(pan.X < 0 && pan.Y > 0 && Math.Abs(pan.X) < before!.Width * PreviewFit() * zoom / 2
                    && pan.Y < before.Height * PreviewFit() * zoom / 2, "pan lost the preview");
                ResetComparison();
            });
            await check("rapid selection coalesces native reads and ignores stale errors", async () =>
            {
                using var hold = new ManualResetEventSlim();
                var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var old = previewLoader; int reads = 0;
                try
                {
                    previewLoader = (source, output) =>
                    {
                        if (Interlocked.Increment(ref reads) == 1)
                        {
                            entered.SetResult(); hold.Wait(TimeSpan.FromSeconds(5));
                            throw new IOException("stale preview");
                        }
                        return PreviewImages.Load(source, output);
                    };
                    var stale = SelectAsync(jobs[0]); await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
                    var rapid = jobs.Skip(1).Take(20).Select(SelectAsync).ToArray();
                    assert(previewLoading && reads == 1, "concurrent native previews");
                    SetNotice("latest"); hold.Set(); await Task.WhenAll(rapid.Append(stale));
                    assert(reads == 2 && selected == jobs[20] && before is not null && !previewLoading && !previewFailed
                        && notice == "latest", $"obsolete reads or wrong preview: {reads}");
                }
                finally { hold.Set(); previewLoader = old; }
            });
        }
        finally
        {
            RemoveJobs(jobs.ToArray()); settings = initial; batchScope = previousScope;
            focused = null; focusVisible = false; RenderCurrent();
        }
    }
}
