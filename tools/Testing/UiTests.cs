using System.Text.Json;
using ImageMagick;
using ImageUpscaler.Core;
using ImageUpscaler.Platform;
using ImageUpscaler.Updates;
using ImageUpscaler.Testing;
using SkiaSharp;

namespace ImageUpscaler.UI;

public sealed partial class MainWindow
{
    public async Task<int> RunUiTestsAsync(string report)
    {
        var checks = new List<object>();
        var passed = 0; var failed = 0;
        async Task Check(string name, Func<Task> action)
        {
            try { await action(); checks.Add(new { Name = name, Passed = true }); passed++; }
            catch (Exception ex) { checks.Add(new { Name = name, Passed = false, Detail = ex.ToString() }); failed++; }
        }
        void Assert(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
        var work = AppPaths.EnsureTemporary(Path.Combine(AppPaths.Temp, "ui-verification"));
        Directory.CreateDirectory(work);
        var artwork = Path.Combine(work, "Aurora study.png"); Fixtures.CreateArtwork(artwork);
        var alpha = Path.Combine(work, "Transparent mark.png"); Fixtures.CreateAlpha(alpha);

        await Check("version badge and octicon tray repository link", () =>
        {
            var opened = new List<string>(); var originalOpener = repositoryOpener;
            repositoryOpener = opened.Add;
            try
            {
                Assert(ReleaseInfo.CurrentVersion.ToString(3) == typeof(MainWindow).Assembly.GetName().Version!.ToString(3), "badge version differs from assembly");
                ClickTarget("repository");
                Assert(tray?.RepositoryItem.Image is Bitmap && tray.RepositoryItem.Text == T("GitHub 저장소", "GitHub repository"), "tray Octicon or repository item missing");
                tray!.RepositoryItem.PerformClick();
                Assert(opened.Count == 2 && opened.All(url => url == "https://github.com/deuxdoom/ImageUpscaler"), "header/tray did not open the official repository");
            }
            finally { repositoryOpener = originalOpener; }
            return Task.CompletedTask;
        });
        await Check("dark tray menu image margin", () =>
        {
            var menu = tray!.Menu; menu.PerformLayout();
            using var bitmap = new Bitmap(menu.Width, menu.Height);
            menu.DrawToBitmap(bitmap, new Rectangle(Point.Empty, menu.Size));
            bitmap.Save(Path.Combine(AppPaths.Root, "tools", "reports", "ui-tray-menu.png"));
            var open = menu.Items[0].Bounds; var repository = tray.RepositoryItem.Bounds;
            var margin = bitmap.GetPixel(open.Left + 6, open.Top + open.Height / 2);
            Assert(margin.R < 60 && margin.G < 60 && margin.B < 70, $"tray image margin is light: {margin}");
            var iconPixels = 0;
            for (var y = repository.Top; y < repository.Bottom; y++)
                for (var x = repository.Left; x < repository.Left + menu.ImageScalingSize.Width + 8; x++)
                    if (bitmap.GetPixel(x, y).GetBrightness() > .7f) iconPixels++;
            Assert(iconPixels > 10, "GitHub Octicon is not visible on the tray menu");
            return Task.CompletedTask;
        });
        await Check("mouse highlight only while pressed; keyboard focus ring after Tab", () =>
        {
            bool Ring(string id) => hits.Any(h => h.Id == id && (h.Id == pressed || focusVisible && h.Id == focused));
            RenderCurrent(); var hit = hits.First(h => h.Id == "scale-2" && h.Enabled);
            var point = new Point((int)(hit.Bounds.MidX * dpi), (int)(hit.Bounds.MidY * dpi));
            MousePressed(canvas, new MouseEventArgs(MouseButtons.Left, 1, point.X, point.Y, 0)); RenderCurrent();
            Assert(Ring("scale-2"), "pressed button is not highlighted");
            MouseReleased(canvas, new MouseEventArgs(MouseButtons.Left, 1, point.X, point.Y, 0)); RenderCurrent();
            Assert(!Ring("scale-2") && pressed is null && !focusVisible, "highlight remained after mouse release");
            Keyboard(this, new KeyEventArgs(Keys.Tab)); RenderCurrent();
            Assert(focusVisible && focused is not null && Ring(focused), "keyboard focus ring missing");
            focused = null; focusVisible = false; RenderCurrent();
            return Task.CompletedTask;
        });

        await Check("no Vulkan disables AI modes and keeps the saved preference", async () =>
        {
            await vulkanCheck;
            Assert(vulkan.Support == VulkanSupport.Available, $"startup probe: {vulkan.Support} {vulkan.Detail}");
            var original = settings; var detected = vulkan; settings = settings with { Mode = UpscaleMode.Photo };
            try
            {
                ApplyVulkanStatus(new(VulkanSupport.Unavailable, "테스트: Vulkan 없음.", []));
                RenderCurrent();
                Assert(settings.Mode == UpscaleMode.Faithful && restoreMode == UpscaleMode.Photo, "AI mode was not switched to faithful");
                Assert(!hits.First(h => h.Id == "mode-Photo").Enabled && !hits.First(h => h.Id == "mode-Illustration").Enabled && hits.First(h => h.Id == "mode-PixelArt").Enabled, "AI mode cards still enabled");
                ChangeMode(UpscaleMode.Illustration); Assert(settings.Mode == UpscaleMode.Faithful, "disabled AI mode accepted");
                SaveScreenshot(Path.Combine(AppPaths.Root, "tools", "reports", "ui-no-vulkan.png"));
                ApplyVulkanStatus(new(VulkanSupport.Available, "test GPU", ["test GPU"]));
                Assert(settings.Mode == UpscaleMode.Photo && restoreMode is null, "AI preference not restored");
            }
            finally { ApplyVulkanStatus(detected); settings = original; restoreMode = null; RenderCurrent(); }
        });
        await Check("native frameless window and icon", () =>
        {
            Assert(IsHandleCreated && FormBorderStyle == FormBorderStyle.None && Icon is not null, "native shell/brand missing");
            SaveScreenshot(Path.Combine(AppPaths.Root, "tools", "reports", "ui-empty.png"));
            return Task.CompletedTask;
        });
        await Check("minimum layout and 150% DPI", () =>
        {
            SaveScreenshot(Path.Combine(AppPaths.Root, "tools", "reports", "ui-small.png"), 1080, 730);
            var format = hits.First(h => h.Id == "format-PNG").Bounds;
            var start = hits.First(h => h.Id == "start").Bounds;
            Assert(format.Bottom < start.Top, "format/start controls overlap at minimum size");
            Assert(hits.All(h => h.Bounds.Left >= 0 && h.Bounds.Top >= 0 && h.Bounds.Right <= width && h.Bounds.Bottom <= height), "control outside canvas");
            SaveScreenshot(Path.Combine(AppPaths.Root, "tools", "reports", "ui-dpi150.png"), 1890, 1230, 1.5f);
            Assert(Math.Abs(width - 1260) < 1 && Math.Abs(height - 820) < 1, "DPI geometry changed logical layout");
            RenderCurrent(); return Task.CompletedTask;
        });
        await Check("tray minimize / restore / status", async () =>
        {
            Assert(tray?.Visible == true, "tray icon not registered");
            var notices = new List<string>(); var notifier = tray!.Notifier;
            tray.Notifier = (title, text) => notices.Add(title + " / " + text);
            try
            {
                WindowState = FormWindowState.Minimized; await Task.Delay(150);
                Assert(!Visible, "minimized window remained visible");
                Assert(notices.Count == 1 && notices[0].StartsWith(T("트레이로 이동했습니다", "Moved to the tray")), "tray move notice missing: " + string.Join(" | ", notices));
                tray.SetStatus("검증 진행 중"); tray.Restore(); await Task.Delay(100);
                Assert(Visible && WindowState == FormWindowState.Normal, "tray restore failed");
                // A second launch posts this message; the hidden window must come back.
                Hide(); var message = new Message { HWnd = Handle, Msg = SingleInstance.ShowMessage };
                WndProc(ref message); await Task.Delay(100);
                Assert(Visible && WindowState == FormWindowState.Normal && notices.Count == 1, "second-launch message did not restore the window");
            }
            finally { tray.Notifier = notifier; tray.SetStatus(null); RenderCurrent(); }
        });
        await Check("window placement: first run centered, last place restored on screen", () =>
        {
            var area = new Rectangle(0, 0, 1920, 1040); var second = new Rectangle(1920, 0, 1280, 1000);
            Assert(WindowLayout.Restore(null, [area]) is null, "first run is not centered");
            Assert(WindowLayout.Restore(new(100, 80, 1260, 820), [area]) == new Rectangle(100, 80, 1260, 820), "saved bounds changed");
            Assert(WindowLayout.Restore(new(2100, 50, 1100, 800), [area, second]) == new Rectangle(2100, 50, 1100, 800), "second monitor place lost");
            Assert(WindowLayout.Restore(new(2100, 50, 1100, 800), [area]) is null, "disconnected monitor not centered");
            Assert(WindowLayout.Restore(new(1500, 600, 1260, 820), [area]) == new Rectangle(660, 220, 1260, 820), "partly hidden window not pulled in");
            Assert(WindowLayout.Restore(new(-40, -30, 2600, 1400), [area]) == area, "oversized window not fitted");
            Assert(WindowLayout.Restore(new(1850, 1010, 1260, 820), [area]) is null, "barely visible corner restored");
            Assert(WindowLayout.Restore(new(10, 10, 0, 820), [area]) is null, "invalid size accepted");
            var normal = Bounds; var placement = Placement();
            Assert(placement == new WindowPlacement(normal.X, normal.Y, normal.Width, normal.Height), "normal placement differs: " + placement);
            ToggleMaximize();
            try { placement = Placement(); Assert(placement.Maximized && placement.X == normal.X && placement.Width == normal.Width, "maximized window did not keep its normal bounds: " + placement); }
            finally { ToggleMaximize(); RenderCurrent(); }
            return Task.CompletedTask;
        });
        await Check("X asks before quitting; confirmation text fits and keys work", () =>
        {
            var asked = 0; var original = confirmExit;
            confirmExit = () => { asked++; return false; };
            try { ClickTarget("close"); Assert(asked == 1 && !IsDisposed && Visible, "window closed without confirmation"); }
            finally { confirmExit = original; }
            var korean = Localization.Korean;
            try
            {
                foreach (var language in new[] { true, false })
                {
                    Localization.Use(language);
                    foreach (var working in new[] { false, true })
                    {
                        using var dialog = new ExitConfirmWindow(working);
                        Assert(dialog.TextFits() && dialog.LogicalWidth >= 400, $"exit dialog text clipped ({language}, {working})");
                        if (!working) dialog.SaveScreenshot(Path.Combine(AppPaths.Root, "tools", "reports", language ? "ui-exit-confirm.png" : "ui-exit-confirm-en.png"));
                    }
                }
            }
            finally { Localization.Use(korean); }
            using (var dialog = new ExitConfirmWindow(false)) { dialog.Press(Keys.Escape); Assert(dialog.DialogResult == DialogResult.Cancel, "Esc did not cancel"); }
            using (var dialog = new ExitConfirmWindow(false)) { dialog.Press(Keys.Enter); Assert(dialog.DialogResult == DialogResult.OK, "Enter did not confirm"); }
            using (var dialog = new ExitConfirmWindow(false)) { dialog.Press(Keys.Tab); dialog.Press(Keys.Enter); Assert(dialog.DialogResult == DialogResult.Cancel, "Tab did not move focus to Cancel"); }
            return Task.CompletedTask;
        });
        await Check("file queue / deduplication / preview", async () =>
        {
            await AddFilesAsync([artwork, alpha]); await AddFilesAsync([artwork]);
            Assert(jobs.Count == 2 && before is not null && selected?.Path == artwork, "queue or preview not ready");
            RenderCurrent();
        });
        await Check("mouse settings / actual batch / comparison", async () =>
        {
            settings = settings with { OutputDirectory = Path.Combine(work, "output") };
            ClickTarget("scale-8"); ClickTarget("mode-Illustration"); ClickTarget("format-WebP");
            Assert(settings.Scale == 8 && settings.Mode == UpscaleMode.Illustration && settings.Format == ExportFormat.WebP, $"click settings: {settings.Scale}/{settings.Mode}/{settings.Format}, DPI {DeviceDpi}, client {ClientSize}");
            ClickTarget("start"); await WaitForBatchAsync();
            Assert(jobs.All(j => j.Status == JobStatus.Done && j.Result?.Width == j.Info.Width * 8), "batch result invalid: " + string.Join(" | ", jobs.Select(j => $"{j.Status}; expected {j.Info.Width * 8}; result {j.Result?.Width}; {j.Error}")));
            Assert(after is not null && selected?.Result is not null, "before/after not loaded");
            // The README capture shows the multi-select state and per-card remove buttons.
            MarkAll(); RenderCurrent(); SavePublicExample(Path.Combine(AppPaths.Root, "docs", "site", "media", "app-comparison.png"));
            marked.Clear(); marked.Add(selected!);
        });
        await Check("comparison drag / zoom / pan / keyboard", () =>
        {
            RenderCurrent();
            var x = previewBounds.Left + previewBounds.Width * split;
            MousePressed(canvas, new MouseEventArgs(MouseButtons.Left, 1, (int)(x * dpi), (int)(previewBounds.MidY * dpi), 0));
            MouseMoved(canvas, new MouseEventArgs(MouseButtons.Left, 1, (int)((previewBounds.Left + previewBounds.Width * .74f) * dpi), (int)(previewBounds.MidY * dpi), 0));
            dragSplit = false; canvas.Capture = false;
            Assert(split > .7f, "comparison slider did not move");
            MouseScrolled(canvas, new MouseEventArgs(MouseButtons.None, 0, (int)(previewBounds.MidX * dpi), (int)(previewBounds.MidY * dpi), 120));
            Assert(zoom > 1, "preview zoom ignored");
            Keyboard(this, new KeyEventArgs(Keys.Left)); Assert(split < .74f, "keyboard comparison ignored");
            focused = null; Keyboard(this, new KeyEventArgs(Keys.Tab)); Assert(focused is not null, "tab focus missing");
            zoom = 1; pan = default; split = .5f; focused = null; RenderCurrent();
            return Task.CompletedTask;
        });
        await Check("transparent preview / JPG guard", async () =>
        {
            await SelectAsync(jobs[1]); RenderCurrent();
            Assert(!hits.First(h => h.Id == "format-JPG").Enabled, "lossy alpha option still enabled");
            SaveScreenshot(Path.Combine(AppPaths.Root, "tools", "reports", "ui-transparency.png"));
        });
        await Check("cancel button / busy queue lock / cleanup", async () =>
        {
            var path = Path.Combine(work, "cancel.png");
            using (var image = new MagickImage(MagickColors.Teal, 768, 768)) image.Write(path);
            RemoveJobs(jobs.ToArray()); await AddFilesAsync([path]);
            settings = settings with { Scale = 4, Mode = UpscaleMode.Photo, Format = ExportFormat.Png };
            RenderCurrent(); ClickTarget("start");
            Assert(batch is not null, "batch not started");
            await AddFilesAsync([artwork]); Assert(jobs.Count == 1, "queue changed during inference");
            RenderCurrent(); ClickTarget("cancel"); await WaitForBatchAsync();
            Assert(jobs[0].Status == JobStatus.Cancelled, "cancel status missing");
            Assert(Directory.GetDirectories(AppPaths.Temp, "job-*").Length == 0, "cancel workspace leaked");
        });
        await Check("card remove button / multi-select trash / keyboard", async () =>
        {
            var copy = Path.Combine(work, "Aurora copy.png"); File.Copy(artwork, copy, true);
            await AddFilesAsync([artwork, alpha, copy]);
            Assert(jobs.Count == 4 && marked.Count == 1 && marked.Contains(jobs[0]), "queue or default mark invalid");
            RenderCurrent(); var remove = hits.First(h => h.Id == "remove-1").Bounds;
            MouseMoved(canvas, new MouseEventArgs(MouseButtons.None, 0, (int)(remove.MidX * dpi), (int)(remove.MidY * dpi), 0));
            Assert(hovered == "remove-1", "remove button hover missing");
            using (var surface = SKSurface.Create(new SKImageInfo(ClientSize.Width, ClientSize.Height)))
            {
                Render(surface.Canvas, ClientSize.Width, ClientSize.Height);
                using var snapshot = surface.Snapshot(); using var pixels = SKBitmap.FromImage(snapshot);
                var tint = pixels.GetPixel((int)(remove.MidX * dpi), (int)((remove.Top + 2) * dpi));
                Assert(tint.Red - Math.Max(tint.Green, tint.Blue) > 20, $"remove hover is not red: {tint}");
            }
            SaveScreenshot(Path.Combine(AppPaths.Root, "tools", "reports", "ui-library-remove.png"));
            hovered = null;
            ClickTarget("remove-1");
            Assert(jobs.Count == 3 && jobs.All(j => j.Path != artwork) && File.Exists(artwork), "card remove failed or touched the source file");
            ClickTarget("job-0"); ClickTarget("job-2", Keys.Shift);
            Assert(marked.Count == 3 && selected == jobs[2], "shift range selection failed");
            ClickTarget("job-1", Keys.Control);
            Assert(marked.Count == 2 && !marked.Contains(jobs[1]), "ctrl toggle failed");
            var kept = jobs[1]; ClickTarget("clear");
            Assert(jobs.Count == 1 && jobs[0] == kept && selected == kept && marked.Contains(kept), "trash removed unselected cards or lost the preview");
            Assert(File.Exists(alpha) && File.Exists(copy), "trash touched source files");
            await AddFilesAsync([artwork]);
            Keyboard(this, new KeyEventArgs(Keys.Control | Keys.A)); Assert(marked.Count == 2, "Ctrl+A did not mark every card");
            Keyboard(this, new KeyEventArgs(Keys.Delete));
            Assert(jobs.Count == 0 && marked.Count == 0 && selected is null && before is null, "Delete key left cards behind");
        });
        await Check("English UI on non-Korean Windows has no untranslated text", async () =>
        {
            var korean = Localization.Korean;
            try
            {
                // Same real photo in both languages; each run leaves its own notice text for the capture.
                Localization.Use(true);
                RemoveJobs(jobs.ToArray());
                var lake = Path.Combine(work, "Mountain lake.png");
                File.Copy(Path.Combine(AppPaths.Root, "docs", "site", "media", "photo-before.png"), lake, true);
                settings = settings with { Scale = 4, Mode = UpscaleMode.Photo, Format = ExportFormat.Png, OutputDirectory = Path.Combine(work, "output") };
                await AddFilesAsync([lake]); ClickTarget("start"); await WaitForBatchAsync();
                split = .5f; SavePublicExample(Path.Combine(AppPaths.Root, "tools", "reports", "ui-korean.png"), 2);
                Localization.Use(false);
                ClickTarget("start"); await WaitForBatchAsync();
                Assert(jobs[0].Status == JobStatus.Done && after is not null, "English batch failed: " + jobs[0].Error);
                split = .5f; draw.Recorded = []; RenderCurrent();
                var hangul = draw.Recorded.Where(text => text.Any(c => c is >= '\uAC00' and <= '\uD7A3')).ToArray();
                Assert(hangul.Length == 0, "untranslated: " + string.Join(" | ", hangul));
                SavePublicExample(Path.Combine(AppPaths.Root, "tools", "reports", "ui-english.png"), 2);
            }
            finally { draw.Recorded = null; Localization.Use(korean); RemoveJobs(jobs.ToArray()); }
        });
        await Check("clear and invalid import feedback", async () =>
        {
            await AddFilesAsync([artwork]);
            RenderCurrent(); ClickTarget("clear"); Assert(jobs.Count == 0 && before is null && after is null, "clear left state behind");
            var corrupt = Path.Combine(work, "invalid.png"); File.WriteAllText(corrupt, "invalid image");
            await AddFilesAsync([corrupt]); Assert(noticeError && jobs.Count == 0, "invalid import silently accepted");
        });
        await RunReviewUiTestsAsync(Check, Assert, work);
        await RunBatchUxTestsAsync(Check, Assert, work);
        await RunLibraryTestsAsync(Check, Assert, work);
        File.WriteAllText(AppPaths.EnsureInside(report), JsonSerializer.Serialize(new { Date = DateTime.UtcNow, DeviceDpi, ClientSize = ClientSize.ToString(), Passed = passed, Failed = failed, Checks = checks }, new JsonSerializerOptions { WriteIndented = true }));
        return failed == 0 ? 0 : 1;
    }

    private void SavePublicExample(string path, int scale = 1)
    {
        var saved = notice;
        try
        {
            if (noticeError || !jobs.All(job => job.Status == JobStatus.Done))
                throw new InvalidOperationException("Example requires successful results");
            notice = T($"완료 {jobs.Count}개 · 결과 파일 찾기로 저장한 이미지를 확인하세요.",
                $"{jobs.Count} done · Use Show result to locate the saved image.");
            SaveScreenshot(path, 1260 * scale, 820 * scale, scale);
        }
        finally { notice = saved; }
    }

    private void RenderCurrent()
    {
        using var surface = SKSurface.Create(new SKImageInfo(ClientSize.Width, ClientSize.Height));
        Render(surface.Canvas, ClientSize.Width, ClientSize.Height);
    }
    private void ClickTarget(string id, Keys modifiers = Keys.None)
    {
        RenderCurrent(); var hit = hits.First(h => h.Id == id && h.Enabled);
        var click = new MouseEventArgs(MouseButtons.Left, 1, (int)(hit.Bounds.MidX * dpi), (int)(hit.Bounds.MidY * dpi), 0);
        var originalKeys = modifierKeys; modifierKeys = () => modifiers;
        try { MousePressed(canvas, click); MouseReleased(canvas, click); }
        finally { modifierKeys = originalKeys; }
    }
    private async Task WaitForBatchAsync()
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (batch is not null && DateTime.UtcNow < deadline) await Task.Delay(50);
        if (batch is not null) { batch.Cancel(); throw new TimeoutException("UI batch exceeded timeout"); }
    }
}
