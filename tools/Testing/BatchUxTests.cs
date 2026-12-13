using ImageUpscaler.Core;
using ImageUpscaler.Testing;
using SkiaSharp;

namespace ImageUpscaler.UI;

public sealed partial class MainWindow
{
    private async Task RunBatchUxTestsAsync(Func<string, Func<Task>, Task> check, Action<bool, string> assert, string work)
    {
        var originalSettings = settings;
        var originalScope = batchScope;
        var originalRevealer = resultRevealer;
        try
        {
            RemoveJobs(jobs.ToArray());
            var opaque = Path.Combine(work, "Batch opaque.png"); Fixtures.CreateOpaque(opaque);
            var alpha = Path.Combine(work, "Batch alpha.png"); Fixtures.CreateAlpha(alpha);
            settings = new(2, UpscaleMode.Faithful, OutputDirectory: Path.Combine(work, "batch-output"));
            await AddFilesAsync([opaque, alpha]);
            await check("queue preflight blocks mixed-alpha JPG before resetting results", async () =>
            {
                settings = settings with { Format = ExportFormat.Jpg }; batchScope = BatchScope.All;
                RenderCurrent();
                assert(!hits.First(h => h.Id == "start").Enabled && !hits.First(h => h.Id == "format-JPG").Enabled, "mixed queue accepted JPG while opaque selected");
                await StartBatchAsync();
                assert(batch is null && jobs.All(j => j.Status == JobStatus.Waiting) && selected == jobs[1] && noticeError, "preflight started work or changed statuses");
                settings = settings with { Format = ExportFormat.Png };
                RenderCurrent(); assert(hits.First(h => h.Id == "start").Enabled, "PNG did not unblock queue");
            });
            await check("preflight includes internal AI size, 8x, side limit and overflow", () =>
            {
                var info = new ImageInfo(2000, 2000, false, "PNG", 8);
                assert(UpscalePreflight.Issue(info, new(2, UpscaleMode.Photo)) is not null, "AI 2x ignored internal 4x");
                assert(UpscalePreflight.Issue(info, new(2, UpscaleMode.Faithful)) is null, "safe CPU resize blocked");
                assert(UpscalePreflight.Issue(info, new(8, UpscaleMode.Faithful)) is not null, "8x limit ignored");
                assert(UpscalePreflight.Issue(info with { Width = 20000, Height = 1 }, new(2, UpscaleMode.PixelArt)) is not null, "side limit ignored");
                assert(UpscalePreflight.Issue(info with { Width = uint.MaxValue, Height = uint.MaxValue }, new(8)) is not null, "uint multiplication overflow");
                assert(UpscalePreflight.Issue(info with { Width = 1500 }, new(2)) is null, "exact 48M internal frame blocked");
                return Task.CompletedTask;
            });
            await check("selected-only run preserves unselected status and completed results", async () =>
            {
                ClickTarget("scope-Selected");
                marked.Clear(); marked.Add(jobs[0]);
                await StartBatchAsync();
                assert(jobs[0].Status == JobStatus.Done && jobs[1].Status == JobStatus.Waiting, "selection affected another job");
                var result = jobs[0].Result;
                var bytes = File.ReadAllBytes(result!.Path);
                marked.Clear(); marked.Add(jobs[1]);
                await StartBatchAsync();
                assert(jobs[1].Status == JobStatus.Done && ReferenceEquals(jobs[0].Result, result) && File.ReadAllBytes(result.Path).SequenceEqual(bytes), "unselected successful output changed");
                marked.Clear(); RenderCurrent();
                assert(!hits.First(h => h.Id == "start").Enabled, "empty selection still runnable");
            });
            await check("unfinished retry keeps successful result and rechecks current settings", async () =>
            {
                var kept = jobs[0].Result;
                jobs[1].Status = JobStatus.Failed; jobs[1].Error = "simulated failure"; jobs[1].Result = null;
                ClickTarget("scope-Unfinished");
                settings = settings with { Format = ExportFormat.Jpg };
                await StartBatchAsync();
                assert(jobs[1].Status == JobStatus.Failed && ReferenceEquals(jobs[0].Result, kept), "invalid retry reset state");
                settings = settings with { Format = ExportFormat.Png };
                await StartBatchAsync();
                assert(jobs.All(j => j.Status == JobStatus.Done) && ReferenceEquals(jobs[0].Result, kept), "retry reprocessed successful item");
                RenderCurrent(); assert(!hits.First(h => h.Id == "start").Enabled, "completed queue offered unfinished work");
            });
            await check("cancellation changes only the frozen batch selection; unfinished resumes", async () =>
            {
                batchScope = BatchScope.Selected;
                var kept = jobs[0].Result;
                marked.Clear(); marked.Add(jobs[1]);
                var task = StartBatchAsync();
                assert(batch is not null, "batch not started synchronously");
                marked.Clear(); marked.Add(jobs[0]);
                batch!.Cancel(); await task;
                assert(jobs[0].Status == JobStatus.Done && ReferenceEquals(jobs[0].Result, kept) && jobs[1].Status == JobStatus.Cancelled, "cancel changed job outside snapshot");
                batchScope = BatchScope.Unfinished;
                await StartBatchAsync();
                assert(jobs.All(j => j.Status == JobStatus.Done) && ReferenceEquals(jobs[0].Result, kept), "cancelled resume touched successful item");
            });
            await check("cancelled rerun retains unstarted results without counting them in progress", async () =>
            {
                batchScope = BatchScope.All;
                var prior = jobs[1].Result!;
                var bytes = File.ReadAllBytes(prior.Path);
                var pending = StartBatchAsync();
                var early = CurrentProgress();
                batch!.Cancel(); await pending;
                assert(early.Finished == 0 && early.Remaining is null && early.Fraction < .5, "old result counted in progress");
                assert(jobs[1].Status == JobStatus.Done && ReferenceEquals(jobs[1].Result, prior)
                    && bytes.SequenceEqual(File.ReadAllBytes(prior.Path)), "lost the unstarted result");
                batchScope = BatchScope.Unfinished;
                await StartBatchAsync();
                assert(ReferenceEquals(jobs[1].Result, prior), "resume reprocessed the retained result");
            });
            await check("comparison composites translucent halves independently", async () =>
            {
                await SelectAsync(jobs[1]);
                try
                {
                    before!.Erase(new SKColor(255, 0, 0, 128));
                    after!.Erase(new SKColor(0, 255, 0, 128));
                    split = .5f;
                    using var surface = SKSurface.Create(new SKImageInfo(1080, 730));
                    Render(surface.Canvas, 1080, 730, 1);
                    using var image = surface.Snapshot(); using var pixels = SKBitmap.FromImage(image);
                    var left = pixels.GetPixel((int)previewBounds.MidX - 60, (int)previewBounds.MidY);
                    var right = pixels.GetPixel((int)previewBounds.MidX + 60, (int)previewBounds.MidY);
                    assert(left.Red > 125 && left.Green < 30 && right.Green > 125 && right.Red < 30,
                        $"comparison blended source into result: {left} / {right}");
                }
                finally { await SelectAsync(jobs[1]); RenderCurrent(); }
            });
            await check("result reveal uses saved path after destination changes; reset centers comparison", async () =>
            {
                await SelectAsync(jobs[1]);
                string? revealed = null; resultRevealer = path => revealed = path;
                settings = settings with { OutputDirectory = Path.Combine(work, "different-destination") };
                ClickTarget("reveal-result");
                assert(revealed == jobs[1].Result!.Path, "revealed the new output folder instead of existing result");
                split = .8f; zoom = 3; pan = new(30, -10);
                ClickTarget("reset-comparison");
                assert(split == .5f && zoom == 1 && pan == default && after is not null, "reset lost result or left comparison shifted");
                var path = jobs[1].Result!.Path; var moved = path + ".moved"; File.Move(path, moved);
                try { revealed = null; RevealResult(); assert(revealed is null && noticeError, "missing result launched explorer"); }
                finally { File.Move(moved, path); }
            });
            await check("batch progress counts failures and estimates from successful work only", () =>
            {
                using var done = new ImageJob { Path = "done", Info = new(100, 100, false, "PNG", 8), Thumbnail = new SKBitmap(1, 1), Status = JobStatus.Done, Result = new("done", 200, 200, false, TimeSpan.FromSeconds(10), "test") };
                using var failed = new ImageJob { Path = "failed", Info = done.Info, Thumbnail = new SKBitmap(1, 1), Status = JobStatus.Failed };
                using var active = new ImageJob { Path = "active", Info = done.Info with { Width = 200 }, Thumbnail = new SKBitmap(1, 1), Status = JobStatus.Processing, Progress = .5 };
                var summary = BatchProgress.Measure([done, failed, active], TimeSpan.FromSeconds(20));
                assert(summary.Finished == 2 && Math.Abs(summary.Fraction - 2.5 / 3) < .001 && summary.Remaining == TimeSpan.FromSeconds(10), "failure/weighted ETA calculation incorrect");
                assert(BatchProgress.Measure([active], TimeSpan.FromSeconds(20)).Remaining is null, "ETA invented without completed sample");
                active.Status = JobStatus.Failed;
                assert(BatchProgress.Measure([done, failed, active], TimeSpan.FromSeconds(20)).Fraction == 1, "failed job prevented reaching 100%");
                return Task.CompletedTask;
            });
            await check("new controls fit compact Korean/English layouts and keyboard focus", () =>
            {
                var korean = Localization.Korean;
                try
                {
                    foreach (var language in new[] { true, false })
                    {
                        Localization.Use(language); batchScope = BatchScope.All; focused = null; focusVisible = false; SetNotice(T("검증 완료", "Checks complete"));
                        draw.Recorded = [];
                        SaveScreenshot(Path.Combine(AppPaths.Root, "tools", "reports", language ? "batch-ux-ko.png" : "batch-ux-en.png"), 1080, 730, 1);
                        foreach (var id in new[] { "scope-All", "scope-Selected", "scope-Unfinished", "reset-comparison", "reveal-result" })
                        {
                            var target = hits.First(h => h.Id == id);
                            assert(hits.Where(h => h.Id != id).All(h => SKRect.Intersect(h.Bounds, target.Bounds).IsEmpty), "overlapping control " + id);
                        }
                        if (!language) assert(draw.Recorded.Contains("Unfinished"), "unfinished label clipped");
                        if (!language) assert(draw.Recorded.All(text => !text.Any(c => c is >= '\uAC00' and <= '\uD7A3')), "new English controls contain Hangul");
                        focused = "scope-All"; focusVisible = true;
                        Keyboard(this, new KeyEventArgs(Keys.Tab)); Keyboard(this, new KeyEventArgs(Keys.Enter));
                        assert(batchScope == BatchScope.Selected, "keyboard cannot switch scope");
                    }
                }
                finally { Localization.Use(korean); draw.Recorded = null; focused = null; focusVisible = false; }
                return Task.CompletedTask;
            });
        }
        finally
        {
            settings = originalSettings; batchScope = originalScope; resultRevealer = originalRevealer;
            RemoveJobs(jobs.ToArray()); RenderCurrent();
        }
    }
}
