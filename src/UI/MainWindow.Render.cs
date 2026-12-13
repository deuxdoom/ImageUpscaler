using ImageUpscaler.Core;
using ImageUpscaler.Updates;
using SkiaSharp;

namespace ImageUpscaler.UI;

public sealed partial class MainWindow
{
    private void Render(SKCanvas c, int pixelsWide, int pixelsHigh, float? fixedDpi = null)
    {
        dpi = fixedDpi ?? WindowLayout.Scale(DeviceDpi / 96f, Screen.FromControl(this).WorkingArea.Size);
        width = pixelsWide / dpi; height = pixelsHigh / dpi;
        c.Clear(Theme.Background); c.Save(); c.Scale(dpi);
        draw.Canvas = c; hits.Clear();
        var targets = batch is null ? BatchTargets() : activeJobs;
        Header(); Library(targets); Workspace(); Settings(targets); Footer();
        foreach (var hit in hits.Where(h => h.Id == pressed || focusVisible && h.Id == focused)) draw.Rect(hit.Bounds.InflateCopy(2), Theme.Mint, 9, true, 1.5f);
        c.Restore();
    }

    private void Header()
    {
        draw.Brand(new(20, 14, 62, 56));
        draw.Text("ImageUpscaler", 70, 35, 17, strong: true);
        draw.Text("DETAIL, REIMAGINED", 71, 51, 9, Theme.Muted);
        Button("repository", new(251, 21, 360, 51), "v" + ReleaseInfo.CurrentVersion, OpenRepository, "github", subtle: true);
        Button("update", new(width - 251, 20, width - 154, 49), T("업데이트", "Update"), async () => await CheckForUpdatesAsync(true), "shield", subtle: true, enabled: !checkingUpdate && !installingUpdate);
        Button("minimize", new(width - 142, 15, width - 103, 54), "", () => WindowState = FormWindowState.Minimized, "minus", subtle: true);
        Button("maximize", new(width - 97, 15, width - 58, 54), "", ToggleMaximize, "maximize", subtle: true);
        Button("close", new(width - 52, 15, width - 13, 54), "", Close, "close", subtle: true);
        draw.Line(0, 72, width, 72, Theme.Border);
    }

    private void Library(ImageJob[] targets)
    {
        var bottom = height - 53;
        draw.Rect(new(0, 73, 238, bottom), Theme.Panel);
        draw.Line(238, 73, 238, bottom, Theme.Border);
        draw.Text(T("라이브러리", "Library"), 24, 112, 14, strong: true);
        if (marked.Count <= 1) draw.Text(jobs.Count.ToString("D2"), 105, 112, 11, Theme.Muted);
        if (marked.Count > 1)
        {
            var picked = T($"{marked.Count}/{jobs.Count} 선택", $"{marked.Count}/{jobs.Count}");
            draw.Text(picked, 176 - draw.Measure(picked, 10), 112, 10, Theme.Accent);
        }
        var editable = batch is null && !loading;
        Button("clear", new(181, 90, 217, 124), "", RemoveMarked, "delete", subtle: true, enabled: editable && marked.Count > 0);
        if (loading) Button("stop-import", new(20, 137, 218, 180), T("추가 중지", "Stop import"), StopImport, "cancel", enabled: !stopImport);
        else Button("add", new(20, 137, 218, 180), T("이미지 추가", "Add images"), PickFiles, "add", enabled: editable);
        var listBottom = bottom - 128;
        if (jobs.Count == 0)
        {
            draw.Icon("image", 98, 276, 40, Theme.Muted.WithAlpha(110));
            draw.CenterText(T("아직 이미지가 없어요", "No images yet"), new(10, 333, 228, 358), 13, Theme.Muted);
            draw.CenterText(T("여기로 끌어다 놓거나", "Drop images here"), new(10, 365, 228, 384), 11, Theme.Muted);
            draw.CenterText(T("추가 버튼을 눌러 주세요", "or use Add images"), new(10, 385, 228, 404), 11, Theme.Muted);
        }
        else
        {
            draw.Canvas.Save(); draw.Canvas.ClipRect(new(8, 192, 229, listBottom));
            visibleRows = Math.Max(1, (int)((listBottom - 192) / 78));
            scroll = Math.Clamp(scroll, 0, Math.Max(0, jobs.Count - visibleRows));
            for (var i = scroll; i < jobs.Count; i++)
            {
                var job = jobs[i]; var y = 194 + (i - scroll) * 78;
                if (y > listBottom) break;
                var row = new SKRect(12, y, 226, y + 70);
                var id = "job-" + i; var removeId = "remove-" + i;
                var remove = new SKRect(198, y + 8, 220, y + 30);
                var removeHover = hovered == removeId && editable;
                if (marked.Contains(job)) { draw.Rect(row, Theme.Raised, 10); draw.Rect(new(12, y + 12, 15, y + 58), Theme.Accent, 2); }
                else if (hovered == id || hovered == removeId) draw.Rect(row, Theme.Raised.WithAlpha(130), 10);
                if (removeHover) draw.Rect(row, Theme.Danger.WithAlpha(120), 10, true);
                else if (job == selected && (marked.Count > 1 || !marked.Contains(job))) draw.Rect(row, Theme.Accent.WithAlpha(160), 10, true);
                Checker(new(24, y + 12, 70, y + 58), 6);
                BitmapFit(job.Thumbnail, new(24, y + 12, 70, y + 58));
                draw.Text(draw.Ellipsis(Path.GetFileName(job.Path), 112, 12), 82, y + 25, 12, strong: job == selected);
                if (removeHover) draw.Rect(remove, Theme.Danger.WithAlpha(72), 6);
                draw.Icon("close", remove.Left + 3, remove.Top + 3, 16, removeHover ? Theme.Error : editable ? Theme.Muted : Theme.Muted.WithAlpha(90));
                draw.Text($"{job.Info.Width} × {job.Info.Height}", 82, y + 43, 10, Theme.Muted);
                var issue = TargetIssue(job);
                var statusColor = issue is not null ? Theme.Error : job.Status == JobStatus.Done ? Theme.Mint : job.Status == JobStatus.Failed ? Theme.Error : Theme.Muted;
                draw.Text(issue is not null ? T("설정 확인", "Check settings") : job.StatusText, 82, y + 59, 10, statusColor);
                var clipped = SKRect.Intersect(row, new(8, 192, 229, listBottom));
                if (!clipped.IsEmpty) Target(id, clipped, () => CardClicked(job));
                var removeClipped = SKRect.Intersect(remove, new(8, 192, 229, listBottom));
                if (!removeClipped.IsEmpty) Target(removeId, removeClipped, () => RemoveJobs([job]), editable);
            }
            draw.Canvas.Restore();
            if (jobs.Count > visibleRows) draw.Text(T($"{scroll + 1}–{Math.Min(jobs.Count, scroll + visibleRows)} / {jobs.Count}  ·  스크롤", $"{scroll + 1}–{Math.Min(jobs.Count, scroll + visibleRows)} / {jobs.Count}  ·  scroll"), 24, listBottom + 17, 10, Theme.Muted);
        }
        BatchControls(bottom, targets);
    }

    private void Workspace()
    {
        var right = width - 305;
        var left = 268f;
        draw.Text(selected is null ? T("더 큰 해상도.", "Higher resolution.") : draw.Ellipsis(Path.GetFileName(selected.Path), right - left - 10, 25), left, 122, 25, strong: true);
        draw.Text(selected is null ? T("변함없는 디테일.", "Detail intact.") : T("원본과 결과를 같은 위치에서 비교하세요", "Compare the original and the result in place"), left, 154, selected is null ? 25 : 13, selected is null ? Theme.Text : Theme.Muted, selected is null);
        if (selected is null) draw.Text(T("최대 8× AI 업스케일링, 투명도까지 그대로.", "Up to 8× AI upscaling, transparency included."), left, 184, 13, Theme.Muted);
        else
        {
            var detail = $"{selected.Info.Width:N0} × {selected.Info.Height:N0} px  ·  {selected.Info.Format}";
            if (selected.Info.HasAlpha) detail += T("  ·  투명 이미지", "  ·  transparent");
            draw.Text(detail, left, 178, 11, Theme.Muted);
        }
        previewBounds = new(left, 211, right, height - 164);
        draw.Rect(previewBounds, SKColor.Parse("#14171E"), 16);
        draw.Rect(previewBounds, Theme.Border, 16, true);
        if (before is null && selected is not null)
        {
            var status = previewFailed ? T("미리보기를 읽지 못했습니다", "Could not load preview")
                : loading ? T("이미지 확인 중…", "Checking images…") : T("미리보기 불러오는 중…", "Loading preview…");
            draw.CenterText(status, previewBounds, 14, previewFailed ? Theme.Error : Theme.Muted);
        }
        else if (before is null)
        {
            EmptyWorkspace();
        }
        else
        {
            draw.Canvas.Save();
            using var clip = new SKRoundRect(previewBounds.InflateCopy(-1), 15);
            draw.Canvas.ClipRoundRect(clip);
            Checker(previewBounds, 16);
            var fit = PreviewFit();
            ClampPan();
            var imageRect = SKRect.Create(previewBounds.MidX - before.Width * fit * zoom / 2 + pan.X,
                previewBounds.MidY - before.Height * fit * zoom / 2 + pan.Y, before.Width * fit * zoom, before.Height * fit * zoom);
            using var paint = new SKPaint { IsAntialias = true };
            using var originalImage = SKImage.FromBitmap(before);
            var splitX = previewBounds.Left + previewBounds.Width * split;
            draw.Canvas.Save();
            if (after is not null) draw.Canvas.ClipRect(new(previewBounds.Left, previewBounds.Top, splitX, previewBounds.Bottom));
            draw.Canvas.DrawImage(originalImage, imageRect, new SKSamplingOptions(SKFilterMode.Linear), paint);
            draw.Canvas.Restore();
            if (after is not null)
            {
                draw.Canvas.Save(); draw.Canvas.ClipRect(new(splitX, previewBounds.Top, previewBounds.Right, previewBounds.Bottom));
                using var resultImage = SKImage.FromBitmap(after);
                draw.Canvas.DrawImage(resultImage, imageRect, new SKSamplingOptions(SKFilterMode.Linear), paint); draw.Canvas.Restore();
                draw.Line(splitX, previewBounds.Top, splitX, previewBounds.Bottom, Theme.Text.WithAlpha(200), 1.5f);
                draw.Circle(splitX, previewBounds.MidY, 17, Theme.Text);
                draw.Line(splitX - 5, previewBounds.MidY - 5, splitX - 5, previewBounds.MidY + 5, Theme.Background, 2);
                draw.Line(splitX + 5, previewBounds.MidY - 5, splitX + 5, previewBounds.MidY + 5, Theme.Background, 2);
            }
            draw.Canvas.Restore();
            Label(new(left + 14, 225, left + 76, 252), T("원본", "Original"));
            if (after is not null) Label(new(right - 79, 225, right - 14, 252), T("결과", "Result"), Theme.Mint);
            else Label(new(right - 108, 225, right - 14, 252), T("미리보기", "Preview"));
        }
        var under = height - 148;
        Button("reset-comparison", new(left, under - 2, left + 96, under + 31), T("비교 초기화", "Reset view"), ResetComparison, subtle: true, enabled: before is not null);
        if (selected?.Result is not null)
            Button("reveal-result", new(left + 104, under - 2, left + 220, under + 31), T("결과 파일 찾기", "Show result"), RevealResult, "folder", subtle: true);
        Button("fit", new(right - 98, under - 2, right, under + 31), zoom > 1 ? T($"{zoom:0.0}× · 맞춤", $"{zoom:0.0}× · Fit") : T("화면 맞춤", "Fit to view"), () => { zoom = 1; pan = default; canvas.Invalidate(); }, subtle: true, enabled: before is not null);
        var card = new SKRect(left, height - 99, right, height - 65);
        draw.Rect(card, Theme.Panel, 9);
        draw.Icon("shield", left + 11, card.Top + 9, 16, Theme.Mint);
        var issue = selected is null ? null : TargetIssue(selected);
        var summaryText = issue ?? (selected?.Result is { } result ? T($"{result.Width:N0} × {result.Height:N0} px  ·  {result.Elapsed.TotalSeconds:0.0}초  ·  저장 완료", $"{result.Width:N0} × {result.Height:N0} px  ·  {result.Elapsed.TotalSeconds:0.0}s  ·  Saved") : T("선을 드래그해 비교 · 휠 확대 · 드래그 이동", "Drag divider to compare · scroll to zoom · drag to pan"));
        draw.Text(draw.Ellipsis(summaryText, card.Width - 46, 10), left + 36, card.Top + 22, 10, issue is null ? Theme.Muted : Theme.Error);
    }

    private void EmptyWorkspace()
    {
        var x = previewBounds.MidX; var y = previewBounds.MidY - 66;
        draw.Circle(x, y, 62, Theme.Accent.WithAlpha(7));
        draw.Circle(x, y, 48, Theme.Accent.WithAlpha(10));
        draw.Gradient(new(x - 32, y - 32, x + 32, y + 32), 19, SKColor.Parse("#373044"), SKColor.Parse("#24283C"));
        draw.Icon("image", x - 18, y - 18, 36, Theme.Accent);
        draw.Circle(x + 30, y - 28, 13, Theme.Accent);
        draw.Icon("add", x + 21, y - 37, 18, Theme.Background);
        draw.CenterText(loading ? T("이미지 확인 중…", "Checking images…") : T("이미지를 끌어다 놓으세요", "Drop your images here"), new(previewBounds.Left, y + 53, previewBounds.Right, y + 82), 18, strong: true);
        draw.CenterText(T("선명함은 키우고, 작업은 간단하게.", "Sharper results, simpler work."), new(previewBounds.Left, y + 90, previewBounds.Right, y + 113), 12, Theme.Muted);
        Button("upload", new(x - 88, y + 134, x + 88, y + 174), T("파일 찾아보기", "Browse files"), PickFiles, "folder", enabled: !loading && batch is null);
        draw.CenterText("PNG  /  JPG  /  AVIF  /  WebP", new(previewBounds.Left, y + 199, previewBounds.Right, y + 220), 10, Theme.Muted);
    }

    private void Settings(ImageJob[] targets)
    {
        var x = width - 275;
        var end = width - 24;
        var compact = Math.Clamp((height - 282) / 548, .80f, 1);
        float Y(float value) => 110 + (value - 110) * compact;
        draw.Line(width - 291, 97, width - 291, height - 70, Theme.Border);
        draw.Text(T("업스케일 설정", "Upscale settings"), x, 117, 15, strong: true);
        draw.Text("01", x, Y(159), 10, Theme.Accent);
        draw.Text(T("확대 배율", "Scale"), x + 25, Y(159), 12, strong: true);
        var segmentWidth = (end - x - 8) / 3;
        var scales = new[] { 2, 4, 8 };
        for (var i = 0; i < scales.Length; i++)
        {
            var value = scales[i];
            var rect = new SKRect(x + i * (segmentWidth + 4), Y(175), x + i * (segmentWidth + 4) + segmentWidth, Y(217));
            Button("scale-" + value, rect, value + "×", () => ChangeOutputChoice(settings with { Scale = value }), active: settings.Scale == value, enabled: batch is null);
        }
        var issue = selected is null ? null : TargetIssue(selected);
        var size = selected is null ? T("원본 크기의 최대 8배", "Up to 8× the original size") : $"{selected.Info.Width * settings.Scale:N0} × {selected.Info.Height * settings.Scale:N0} px";
        draw.Text(size, x, Y(239), 11, issue is null ? Theme.Muted : Theme.Error);
        draw.Text("02", x, Y(278), 10, Theme.Accent);
        draw.Text(T("처리 방식", "Method"), x + 25, Y(278), 12, strong: true);
        var noAi = vulkan.BlocksAi ? T("그래픽카드(Vulkan)가 없어 사용할 수 없음", "Unavailable: no Vulkan graphics card") : null;
        ModeCard(UpscaleMode.Photo, T("사진 · AI 복원", "Photo · AI restore"), noAi ?? T("질감과 디테일을 자연스럽게", "Natural texture and detail"), x, Y(295), end, "sparkle", compact);
        ModeCard(UpscaleMode.Illustration, T("일러스트 · AI 복원", "Illustration · AI restore"), noAi ?? T("그림과 선을 더 또렷하게", "Crisper drawings and lines"), x, Y(362), end, "image", compact);
        ModeCard(UpscaleMode.Faithful, T("원본 보존", "Faithful"), T("디테일 추정 없는 부드러운 확대", "Smooth resize, no invented detail"), x, Y(429), end, "shield", compact);
        ModeCard(UpscaleMode.PixelArt, T("픽셀아트", "Pixel art"), T("픽셀 경계를 그대로 유지", "Keeps pixel edges exact"), x, Y(496), end, "maximize", compact);
        draw.Text("03", x, Y(589), 10, Theme.Accent);
        draw.Text(T("저장 형식", "Format"), x + 25, Y(589), 12, strong: true);
        var formats = new[] { (ExportFormat.Png, "PNG"), (ExportFormat.WebP, "WebP"), (ExportFormat.Jpg, "JPG"), (ExportFormat.Avif, "AVIF") };
        var fw = (end - x - 9) / 4;
        for (var i = 0; i < formats.Length; i++)
        {
            var f = formats[i]; var alphaBlocked = f.Item1 == ExportFormat.Jpg && targets.Any(j => j.Info.HasAlpha);
            Button("format-" + f.Item2, new(x + i * (fw + 3), Y(605), x + i * (fw + 3) + fw, Y(637)), f.Item2,
                () => ChangeOutputChoice(settings with { Format = f.Item1 }), active: settings.Format == f.Item1, enabled: batch is null && !alphaBlocked);
        }
        draw.Text(settings.Format is ExportFormat.Png or ExportFormat.WebP ? T("무손실 저장 · 투명도 지원", "Lossless · transparency supported") : settings.Format == ExportFormat.Avif ? T("고품질 4:4:4 · 투명도 지원", "High quality 4:4:4 · transparency") : T("고품질 저장 · 투명 이미지 불가", "High quality · no transparency"), x, Y(658), 10, Theme.Muted);
        // Bottom controls stay aligned even when the window grows.
        var bottom = height - 65;
        Button("destination", new(x, bottom - 95, end, bottom - 62), T("저장 위치  ·  ", "Save to  ·  ") + (settings.OutputDirectory is null ? "output" : Path.GetFileName(settings.OutputDirectory)), PickOutput, "folder", subtle: true, enabled: batch is null);
        if (batch is not null)
        {
            draw.Rect(new(x, bottom - 56, end, bottom - 6), Theme.Raised, 12);
            var summary = CurrentProgress();
            var progress = summary.Fraction;
            draw.Rect(new(x, bottom - 9, x + (end - x) * (float)progress, bottom - 6), Theme.Accent, 2);
            draw.Text(T($"처리 {summary.Finished}/{summary.Total} · {progress:P0}", $"Processed {summary.Finished}/{summary.Total} · {progress:P0}"), x + 12, bottom - 35, 12, strong: true);
            var timing = summary.Remaining is { } remaining
                ? T($"약 {Duration(remaining)} 남음", $"About {Duration(remaining)} left") : T("남은 시간 계산 중", "Estimating time left");
            draw.Text(Duration(batchClock.Elapsed) + " · " + timing, x + 12, bottom - 18, 9, Theme.Muted);
            Button("cancel", new(end - 44, bottom - 50, end - 6, bottom - 12), "", () => { batch?.Cancel(); SetNotice(T("작업을 취소하는 중입니다…", "Cancelling…")); }, "cancel", subtle: true);
        }
        else
        {
            var blocked = targets.Any(j => TargetIssue(j) is not null);
            var label = blocked ? T("설정을 확인해 주세요", "Check settings")
                : targets.Length > 0 ? T($"{targets.Length}개 이미지 업스케일", $"Upscale {targets.Length} images") : T("처리할 이미지 없음", "No images to process");
            Button("start", new(x, bottom - 56, end, bottom - 6), label, async () => await StartBatchAsync(), "sparkle", primary: true, enabled: targets.Length > 0 && !blocked && !loading);
        }
    }

    private void Footer()
    {
        draw.Line(0, height - 53, width, height - 53, Theme.Border);
        draw.Circle(25, height - 27, 3, noticeError ? Theme.Error : Theme.Mint);
        draw.Text(draw.Ellipsis(notice, width - 282, 11), 38, height - 23, 11, noticeError ? Theme.Error : Theme.Muted);
        Button("output", new(width - 225, height - 43, width - 100, height - 11), T("결과 폴더", "Output folder"), OpenOutput, "folder", subtle: true);
        draw.Text(T("Ctrl+O 추가", "Ctrl+O to add"), width - 92, height - 23, 10, Theme.Muted);
    }

    private void ModeCard(UpscaleMode mode, string title, string description, float x, float y, float right, string icon, float compact = 1)
    {
        var id = "mode-" + mode; var rect = new SKRect(x, y, right, y + 59 * compact); var active = settings.Mode == mode;
        var available = ModeAvailable(mode);
        draw.Rect(rect, active ? SKColor.Parse("#292537") : hovered == id && available ? Theme.Raised : Theme.Panel, 10);
        draw.Rect(rect, active ? Theme.Accent.WithAlpha(180) : Theme.Border, 10, true);
        draw.Icon(icon, x + 12, y + 17, 21, active ? Theme.Accent : available ? Theme.Muted : Theme.Muted.WithAlpha(90));
        draw.Text(title, x + 44, y + 24, 12, active ? Theme.Text : available ? Theme.Muted : Theme.Muted.WithAlpha(110), true);
        draw.Text(description, x + 44, y + 43 * compact, 10, available ? Theme.Muted : Theme.Error.WithAlpha(200));
        if (active) draw.Circle(right - 16, y + 19, 3, Theme.Accent);
        Target(id, rect, () => ChangeMode(mode), batch is null && available);
    }

    private void Button(string id, SKRect rect, string text, Action action, string? icon = null,
        bool primary = false, bool subtle = false, bool active = false, bool enabled = true)
    {
        var hover = hovered == id && enabled;
        var background = primary ? enabled ? Theme.Accent : SKColor.Parse("#302D3E") : active ? SKColor.Parse("#383047") : hover ? Theme.Raised : subtle ? SKColors.Transparent : Theme.Raised;
        var foreground = primary && enabled ? Theme.Background : !enabled ? Theme.Muted.WithAlpha(90) : active ? Theme.Accent : Theme.Text;
        draw.Rect(rect, background, primary ? 12 : 8);
        if (primary && enabled) draw.SignatureGradient(rect, 12);
        if (active) draw.Rect(rect, Theme.Accent.WithAlpha(100), 8, true);
        if (icon is not null)
        {
            var x = text.Length > 0 ? rect.Left + 13 : rect.MidX - 10;
            draw.Icon(icon, x, rect.MidY - 10, 20, foreground);
        }
        if (text.Length > 0)
        {
            var textRect = icon is not null ? new SKRect(rect.Left + 24, rect.Top, rect.Right, rect.Bottom) : rect;
            draw.CenterText(draw.Ellipsis(text, textRect.Width - 14, primary ? 13 : 12), textRect, primary ? 13 : 12, foreground, primary || active);
        }
        Target(id, rect, action, enabled);
    }

    private void Target(string id, SKRect rect, Action action, bool enabled = true) => hits.Add(new(id, rect, action, enabled));
    private void Label(SKRect rect, string text, SKColor? color = null) { draw.Rect(rect, Theme.Background.WithAlpha(210), 7); draw.CenterText(text, rect, 10, color ?? Theme.Text); }

    private void Checker(SKRect rect, float cell)
    {
        draw.Canvas.Save(); draw.Canvas.ClipRect(rect);
        draw.Rect(rect, SKColor.Parse("#1C2028"));
        using var paint = new SKPaint { Color = SKColor.Parse("#242932") };
        for (var y = 0; y < rect.Height / cell; y++)
            for (var x = 0; x < rect.Width / cell; x++)
                if ((x + y) % 2 == 0) draw.Canvas.DrawRect(SKRect.Create(rect.Left + x * cell, rect.Top + y * cell, cell, cell), paint);
        draw.Canvas.Restore();
    }

    private void BitmapFit(SKBitmap image, SKRect rect)
    {
        var fit = Math.Min(rect.Width / image.Width, rect.Height / image.Height);
        var target = SKRect.Create(rect.MidX - image.Width * fit / 2, rect.MidY - image.Height * fit / 2, image.Width * fit, image.Height * fit);
        using var paint = new SKPaint { IsAntialias = true };
        using var skImage = SKImage.FromBitmap(image);
        draw.Canvas.DrawImage(skImage, target, new SKSamplingOptions(SKFilterMode.Linear), paint);
    }
}

internal static class RectExtensions
{
    public static SKRect InflateCopy(this SKRect rect, float amount) { rect.Inflate(amount, amount); return rect; }
}
