using System.Diagnostics;
using ImageUpscaler.Imaging;

namespace ImageUpscaler.UI;

public sealed partial class MainWindow
{
    private bool stopImport;
    private bool previewLoading;
    private bool previewFailed;
    private readonly SemaphoreSlim previewGate = new(1, 1);
    private int visibleRows = 1;

    private void StopImport()
    {
        if (!loading) return;
        stopImport = true;
        SetNotice(T("현재 이미지를 확인한 뒤 추가를 중지합니다.", "Stopping after the current image."));
    }

    public async Task AddFilesAsync(IEnumerable<string> paths)
    {
        if (batch is not null || loading || installingUpdate || IsDisposed) return;
        loading = true; stopImport = false;
        var known = jobs.Select(j => j.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        int added = 0, duplicates = 0, errors = 0;
        string? firstError = null;
        var total = paths.TryGetNonEnumeratedCount(out var count) ? "/" + count : "";
        var refresh = Stopwatch.StartNew();
        SetNotice(T($"이미지 확인 중 0{total} · Esc로 중지", $"Checking images 0{total} · Esc to stop"));
        try
        {
            foreach (var path in paths)
            {
                if (IsDisposed || stopImport) break;
                try
                {
                    var normalized = Path.GetFullPath(path);
                    if (!known.Add(normalized)) duplicates++;
                    else
                    {
                        var decoded = await Task.Run(() => ImageCodec.ReadForQueue(normalized));
                        if (IsDisposed) { decoded.Thumbnail.Dispose(); break; }
                        var job = new ImageJob { Path = normalized, Info = decoded.Info, Thumbnail = decoded.Thumbnail };
                        jobs.Add(job); added++;
                        if (selected is null) { selected = anchor = job; marked.Add(job); }
                    }
                }
                catch (Exception ex) { errors++; firstError ??= Path.GetFileName(path) + " · " + ex.Message; }
                if (refresh.ElapsedMilliseconds >= 100 && !stopImport && !IsDisposed)
                {
                    var scanned = added + errors + duplicates;
                    SetNotice(T($"이미지 확인 중 {scanned}{total} · Esc로 중지", $"Checking images {scanned}{total} · Esc to stop"));
                    refresh.Restart();
                    await Task.Delay(1);
                }
            }
        }
        catch (Exception ex) { errors++; firstError ??= ex.Message; }
        finally { loading = false; }
        if (IsDisposed) return;
        var summary = (stopImport ? T("추가 중지 · ", "Import stopped · ") : "")
            + T($"{added}개 추가", $"{added} added")
            + (duplicates > 0 ? T($" · 중복 {duplicates}개", $" · {duplicates} duplicates") : "")
            + (errors > 0 ? T($" · 실패 {errors}개 · ", $" · {errors} failed · ") + firstError : "");
        SetNotice(summary, errors > 0);
        if (selected is not null && before is null && !previewLoading) await SelectAsync(selected);
    }

    private async Task SelectAsync(ImageJob job)
    {
        selected = job; zoom = 1; pan = default;
        var version = ++previewVersion;
        before?.Dispose(); before = null; after?.Dispose(); after = null;
        previewLoading = true; previewFailed = false;
        canvas.Invalidate();
        // Native decodes cannot be interrupted. Skip superseded requests before opening another file.
        await previewGate.WaitAsync();
        try
        {
            if (version != previewVersion || IsDisposed) return;
            var output = job.Result?.Path;
            using var images = await Task.Run(() => previewLoader(job.Path, output));
            if (version != previewVersion || IsDisposed) return;
            (before, after) = images.Take();
        }
        catch (Exception ex)
        {
            if (version != previewVersion || IsDisposed) return;
            previewFailed = true;
            if (batch is null && !loading) SetNotice(ex.Message, true);
        }
        finally
        {
            previewGate.Release();
            if (version == previewVersion && !IsDisposed) { previewLoading = false; canvas.Invalidate(); }
        }
    }

    private void ScrollTo(ImageJob job)
    {
        var index = jobs.IndexOf(job);
        if (index >= 0) scroll = Math.Clamp(scroll, Math.Max(0, index - visibleRows + 1), index);
    }

    private void NavigateLibrary(Keys keys)
    {
        if (jobs.Count == 0) return;
        var current = selected is null ? 0 : jobs.IndexOf(selected);
        var offset = (keys & Keys.KeyCode) switch
        {
            Keys.Home => -jobs.Count, Keys.End => jobs.Count,
            Keys.PageUp => -visibleRows, Keys.PageDown => visibleRows,
            Keys.Up => -1, _ => 1
        };
        var index = Math.Clamp(current + offset, 0, jobs.Count - 1);
        focused = "job-" + index; focusVisible = true;
        ScrollTo(jobs[index]);
        ChooseCard(jobs[index], keys & Keys.Shift);
    }
}
