using ImageUpscaler.Core;
using ImageUpscaler.Platform;
using ImageUpscaler.Updates;

namespace ImageUpscaler.UI;

public sealed partial class MainWindow
{
    private TrayController? tray;
    private readonly CancellationTokenSource lifetime = new();
    private bool checkingUpdate;
    private bool installingUpdate;
    private ReleaseInfo? pendingUpdate;
    private DateTime trayRefreshed;
    private Action<string> repositoryOpener = RepositoryLink.Open;
    private Func<string> updateWorkspace = () =>
    {
        var path = AppPaths.EnsureTemporary(Path.Combine(AppPaths.Temp, "update-" + Guid.NewGuid().ToString("N")));
        Directory.CreateDirectory(path);
        return path;
    };

    private void InitializeTrayAndUpdates(bool checksEnabled)
    {
        tray = new TrayController(Icon!, RestoreFromTray, async () => await CheckForUpdatesAsync(true), CloseWithoutPrompt, OpenRepository);
        Resize += (_, _) =>
        {
            if (WindowState != FormWindowState.Minimized || !tray.Visible || !Visible) return;
            Hide();
            tray.Notify(T("트레이로 이동했습니다", "Moved to the tray"), batch is null
                ? T("ImageUpscaler가 계속 실행 중입니다. 트레이 아이콘을 더블 클릭하면 다시 열립니다.", "ImageUpscaler is still running. Double-click the tray icon to reopen it.")
                : T("업스케일은 계속 진행됩니다. 트레이 아이콘을 더블 클릭하면 다시 열립니다.", "Upscaling continues. Double-click the tray icon to reopen it."));
        };
        Shown += async (_, _) =>
        {
            _ = UpdateTransaction.NotifyStartedAndCleanupAsync();
            if (checksEnabled && SettingsStore.Read().CheckUpdates) await CheckForUpdatesAsync(false);
        };
    }

    private void RestoreFromTray()
    {
        Show(); WindowState = FormWindowState.Normal; Activate(); BringToFront(); ImageUpscaler.Platform.NativeWindow.Foreground(Handle);
    }

    private void OpenRepository()
    {
        try { repositoryOpener(RepositoryLink.Url); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        { SetNotice(T("GitHub 저장소를 열지 못했습니다: ", "Could not open the GitHub repository: ") + ex.Message, true); }
    }

    private void RefreshTray()
    {
        if (tray is null || DateTime.UtcNow - trayRefreshed < TimeSpan.FromSeconds(1)) return;
        trayRefreshed = DateTime.UtcNow;
        tray.SetStatus(batch is null ? null : T("업스케일 ", "Upscaling ") + CurrentProgress().Fraction.ToString("P0"));
    }

    private async Task CheckForUpdatesAsync(bool manual)
    {
        if (checkingUpdate || installingUpdate) return;
        checkingUpdate = true;
        try
        {
            if (manual) SetNotice(T("공식 GitHub 릴리스 확인 중…", "Checking official GitHub releases…"));
            using var client = new UpdateClient();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token); timeout.CancelAfter(TimeSpan.FromSeconds(20));
            var release = await client.CheckAsync(timeout.Token);
            if (IsDisposed) return;
            if (release is null) { if (manual) SetNotice(T("설치 가능한 새 정식 릴리스가 없습니다. 현재 버전 ", "No newer release is available. Current version ") + ReleaseInfo.CurrentVersion); return; }
            pendingUpdate = release;
            SetNotice(T($"새 버전 {release.Tag} 준비 · SHA256 검증 후 업데이트합니다.", $"New version {release.Tag} found · it will be installed after SHA256 verification."));
            if (batch is null && !loading && (manual || SettingsStore.Read().AutoInstallUpdates)) await InstallUpdateAsync();
        }
        catch (OperationCanceledException) { if (manual && !IsDisposed) SetNotice(T("업데이트 확인 시간이 초과되었거나 취소되었습니다.", "The update check timed out or was cancelled."), true); }
        catch (Exception ex) { if (manual && !IsDisposed) SetNotice(T("업데이트 확인 실패: ", "Update check failed: ") + ex.Message, true); }
        finally { checkingUpdate = false; }
    }

    private async Task InstallUpdateAsync()
    {
        if (pendingUpdate is null || batch is not null || loading || installingUpdate) return;
        if (Environment.GetEnvironmentVariable("IMAGEUPSCALER_EXE") is null) { SetNotice(T("업데이트는 dist/ImageUpscaler.exe 배포본에서 사용할 수 있습니다.", "Updates work in the released ImageUpscaler.exe."), true); return; }
        installingUpdate = true;
        var release = pendingUpdate;
        // Consume this request once. A cancelled or failed install needs a fresh check.
        pendingUpdate = null;
        string? workspace = null;
        UpdateWindow? dialog = null;
        var launched = false;
        using var downloadCancel = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        try
        {
            workspace = updateWorkspace();
            dialog = new UpdateWindow(release.Tag, cancellable: true);
            dialog.CancelRequested += () => downloadCancel.Cancel();
            dialog.FormClosed += (_, _) => dialog.Dispose();
            dialog.Show(this);
            Enabled = false;
            using var client = new UpdateClient();
            var destination = Path.Combine(workspace, "download.exe");
            var reporter = new Progress<UpscaleProgress>(p => dialog.Report(p));
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(downloadCancel.Token);
            deadline.CancelAfter(TimeSpan.FromMinutes(8));
            await client.DownloadAsync(release, destination, reporter, deadline.Token);
            deadline.Token.ThrowIfCancellationRequested();
            using var helper = UpdatePlan.LaunchHelper(release, destination, workspace);
            launched = true;
            dialog.CompleteTransfer();
            installingUpdate = false;
            CloseWithoutPrompt();
        }
        catch (OperationCanceledException)
        {
            if (!IsDisposed)
            {
                if (downloadCancel.IsCancellationRequested) SetNotice(T("업데이트 다운로드를 취소했습니다.", "The update download was cancelled."));
                else SetNotice(T("업데이트 다운로드 시간이 초과되었습니다.", "The update download timed out."), true);
            }
            dialog?.CompleteTransfer();
        }
        catch (Exception ex) { dialog?.Failed(ex.Message); if (!IsDisposed) SetNotice(T("업데이트 실패: ", "Update failed: ") + ex.Message, true); if (dialog is { Visible: false }) dialog.Dispose(); }
        finally
        {
            installingUpdate = false;
            if (!IsDisposed) Enabled = true;
            if (!launched && workspace is not null) AppPaths.RemoveWorkspace(workspace);
            if (!launched && closeWhenDone && !IsDisposed) Close();
        }
    }
}
