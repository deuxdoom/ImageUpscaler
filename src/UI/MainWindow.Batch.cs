using System.Diagnostics;
using ImageUpscaler.Core;
using ImageUpscaler.Engine;
using SkiaSharp;

namespace ImageUpscaler.UI;

public sealed partial class MainWindow
{
    private BatchScope batchScope;
    private ImageJob[] activeJobs = [];
    private int startedJobs;
    private BatchProgress CurrentProgress() => BatchProgress.Measure(activeJobs, batchClock.Elapsed, startedJobs);
    private readonly Stopwatch batchClock = new();
    private Action<string> resultRevealer = path => Process.Start(new ProcessStartInfo("explorer.exe")
        { Arguments = "/select,\"" + path + "\"", UseShellExecute = false });

    private bool InScope(ImageJob j) => batchScope switch
    {
        BatchScope.Selected => marked.Contains(j),
        BatchScope.Unfinished => j.Status != JobStatus.Done,
        _ => true
    };
    private ImageJob[] BatchTargets() => jobs.Where(InScope).ToArray();
    private string? TargetIssue(ImageJob job) =>
        batch is null && InScope(job) ? UpscalePreflight.Issue(job.Info, settings) : null;

    private void ChangeOutputChoice(UpscaleSettings options)
    {
        if (batch is not null) return;
        settings = options;
        if (loading) { canvas.Invalidate(); return; }
        var issue = selected is null ? null : TargetIssue(selected);
        if (issue is not null) SetNotice(issue, true);
        else if (jobs.Any(job => TargetIssue(job) is not null))
            SetNotice(T("카드 보기에서 다른 이미지의 설정을 확인하세요.", "Use Review to check the other blocked images."), true);
        else SetNotice(T($"출력 설정 · {settings.Scale}× · {settings.Extension[1..].ToUpperInvariant()}",
            $"Output settings · {settings.Scale}× · {settings.Extension[1..].ToUpperInvariant()}"));
    }

    private Task ShowProblemAsync(ImageJob job)
    {
        if (TargetIssue(job) is not { } issue || !jobs.Contains(job)) return Task.CompletedTask;
        ScrollTo(job);
        SetNotice(issue + " · " + Path.GetFileName(job.Path), true);
        return SelectAsync(job);
    }

    private void ChangeBatchScope(BatchScope value)
    {
        if (batch is not null) return;
        batchScope = value;
        SetNotice(value switch
        {
            BatchScope.Selected => T("Ctrl·Shift 클릭으로 고른 이미지만 처리합니다.", "Process only images selected with Ctrl/Shift-click."),
            BatchScope.Unfinished => T("대기·실패·취소 항목만 처리하고 완료 결과는 유지합니다.", "Process waiting, failed and cancelled items; keep completed results."),
            _ => T("목록의 모든 이미지를 현재 설정으로 처리합니다.", "Process every image in the list with the current settings.")
        });
    }

    private async Task StartBatchAsync()
    {
        if (batch is not null || loading || installingUpdate) return;
        var targets = BatchTargets();
        if (targets.Length == 0) return;
        if (settings.UsesAi && vulkan.BlocksAi) { SetNotice(vulkan.Detail + T(" 원본 보존이나 픽셀아트를 선택해 주세요.", " Choose Faithful or Pixel art."), true); return; }
        var options = settings;
        var blocked = targets.FirstOrDefault(j => UpscalePreflight.Issue(j.Info, options) is not null);
        if (blocked is not null)
        {
            await ShowProblemAsync(blocked);
            return;
        }
        var session = batch = new();
        var token = session.Token;
        var completed = 0; var failed = 0;
        activeJobs = targets; startedJobs = 0; batchClock.Restart();
        try
        {
            foreach (var job in targets)
            {
                token.ThrowIfCancellationRequested();
                // A cancelled rerun must leave earlier results on untouched cards accessible.
                startedJobs++;
                var hadResult = job.Result is not null;
                job.Error = null; job.Progress = 0; job.Result = null;
                if (selected == job && hadResult)
                {
                    previewVersion++; after?.Dispose(); after = null;
                    if (before is null) _ = SelectAsync(job);
                }
                job.Status = JobStatus.Processing;
                SetNotice(Path.GetFileName(job.Path) + T(" · 처리 중", " · processing"));
                try
                {
                    var progress = new Progress<UpscaleProgress>(p => { if (!IsDisposed && batch == session && !token.IsCancellationRequested && job.Status == JobStatus.Processing) { job.Progress = p.Fraction; notice = p.Message; canvas.Invalidate(); } });
                    var result = await Task.Run(() => UpscalePipeline.RunAsync(job.Path, options, progress, token), token);
                    job.Result = result; job.Status = JobStatus.Done; job.Progress = 1; completed++;
                    if (selected == job) await SelectAsync(job);
                }
                catch (OperationCanceledException) { job.Status = JobStatus.Cancelled; throw; }
                catch (Exception ex) { job.Status = JobStatus.Failed; job.Error = ex.Message; failed++; SetNotice(ex.Message, true); }
            }
            SetNotice(T($"완료 {completed}개", $"{completed} done") + (failed > 0 ? T($" · 실패 {failed}개 — 미완료를 선택해 재시도하세요.", $" · {failed} failed — choose Unfinished to retry.") : T($" · 저장 위치: {options.OutputDirectory ?? AppPaths.Output}", $" · Saved to: {options.OutputDirectory ?? AppPaths.Output}")), failed > 0);
        }
        catch (OperationCanceledException) { SetNotice(T($"작업 취소 · 완료된 {completed}개 결과는 보존되었습니다. 미완료로 이어서 처리하세요.", $"Cancelled · {completed} finished results kept. Choose Unfinished to continue.")); }
        finally
        {
            foreach (var job in targets.Where(j => j.Status == JobStatus.Waiting)) job.Status = JobStatus.Cancelled;
            batchClock.Stop(); activeJobs = []; startedJobs = 0;
            session.Dispose(); batch = null;
            if (!IsDisposed) canvas.Invalidate();
            if (closeWhenDone) Close();
            else if (!IsDisposed && pendingUpdate is not null && SettingsStore.Read().AutoInstallUpdates) await InstallUpdateAsync();
        }
    }

    private void BatchControls(float bottom, ImageJob[] targets)
    {
        draw.Line(20, bottom - 105, 218, bottom - 105, Theme.Border);
        draw.Text(T("처리 대상", "Process"), 24, bottom - 84, 10, Theme.Muted);
        var choices = new[] { (BatchScope.All, T("전체", "All")), (BatchScope.Selected, T("선택", "Selected")), (BatchScope.Unfinished, T("미완료", "Unfinished")) };
        var edges = new[] { (20f, 64f), (67f, 137f), (140f, 218f) };
        for (var i = 0; i < choices.Length; i++)
        {
            var (value, label) = choices[i];
            Button("scope-" + value, new(edges[i].Item1, bottom - 73, edges[i].Item2, bottom - 42), label,
                () => ChangeBatchScope(value), active: batchScope == value, enabled: batch is null && !loading);
        }
        var blocked = targets.Count(j => TargetIssue(j) is not null);
        if (blocked > 0)
            Button("show-problem", new(20, bottom - 36, 218, bottom - 6),
                T($"설정 확인 {blocked}개 · 카드 보기", $"Review {blocked} blocked"),
                () => { if (targets.FirstOrDefault(j => TargetIssue(j) is not null) is { } job) _ = ShowProblemAsync(job); },
                enabled: !loading);
        else draw.Text(T($"{targets.Length}개 처리 대상 · 원본 유지", $"{targets.Length} to process · originals kept"), 24, bottom - 20, 10, Theme.Muted);
    }

    private void RevealResult()
    {
        var path = selected?.Result?.Path;
        if (path is null) return;
        try
        {
            if (!File.Exists(path)) throw new IOException(T("결과 파일이 이동되거나 삭제되었습니다.", "The result file was moved or deleted."));
            resultRevealer(path);
        }
        catch (Exception ex) { SetNotice(ex.Message, true); }
    }

    private static string Duration(TimeSpan time) => time.TotalHours >= 1 ? $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}" : $"{(int)time.TotalMinutes}:{time.Seconds:00}";

    private void ResetComparison() { split = .5f; zoom = 1; pan = default; canvas.Invalidate(); }
}
