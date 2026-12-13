using System.Diagnostics;
using ImageUpscaler.Core;
using ImageUpscaler.Engine;
using ImageUpscaler.Imaging;
using ImageUpscaler.Platform;
using ImageUpscaler.Updates;
using NativeWindow = ImageUpscaler.Platform.NativeWindow;
using SkiaSharp;

namespace ImageUpscaler.UI;

public sealed partial class MainWindow : Form
{
    private readonly CanvasControl canvas = new();
    private readonly Drawing draw = new();
    private readonly List<HitTarget> hits = [];
    private readonly List<ImageJob> jobs = [];
    private ImageJob? selected;
    private readonly HashSet<ImageJob> marked = [];
    private ImageJob? anchor;
    private Func<Keys> modifierKeys = () => ModifierKeys;
    private VulkanStatus vulkan = VulkanStatus.Checking;
    private Task vulkanCheck = Task.CompletedTask;
    private UpscaleMode? restoreMode;
    private bool exitConfirmed;
    private bool startMaximized;
    private Func<bool> confirmExit;
    private SKBitmap? before;
    private SKBitmap? after;
    private UpscaleSettings settings = new();
    private readonly bool persistSettings;
    private CancellationTokenSource? batch;
    private int previewVersion;
    private bool loading;
    private bool resourcesDisposed;
    private string? layoutScreen;
    private Func<string, string?, PreviewImages> previewLoader = (source, output) => PreviewImages.Load(source, output);
    private bool closeWhenDone;
    private string notice = T("이미지를 추가하고 원하는 배율을 선택해 주세요.", "Add images and choose a scale.");
    private bool noticeError;
    private string? hovered;
    private string? focused;
    private string? pressed;
    private bool focusVisible;
    private float dpi = 1;
    private float width;
    private float height;
    private SKRect previewBounds;
    private float split = .5f;
    private float zoom = 1;
    private SKPoint pan;
    private bool dragSplit;
    private bool dragPan;
    private SKPoint lastMouse;
    private int scroll;
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 120 };

    public MainWindow(bool checkUpdates = true)
    {
        persistSettings = checkUpdates;
        var preferences = persistSettings ? SettingsStore.Read() : AppPreferences.Default;
        settings = preferences.Upscaling;
        // Canvas coordinates are logical; scale the native window once, explicitly.
        AutoScaleMode = AutoScaleMode.None;
        Text = "ImageUpscaler";
        var iconPath = Path.Combine(AppPaths.Assets, "branding", "app.ico");
        if (File.Exists(iconPath)) Icon = new Icon(iconPath);
        FormBorderStyle = FormBorderStyle.None;
        BackColor = Color.FromArgb(16, 18, 23);
        // The monitor under the cursor is where the user launched the app.
        var startScreen = Screen.FromPoint(Cursor.Position);
        var area = startScreen.WorkingArea.Size;
        var initialScale = WindowLayout.Scale(DeviceDpi / 96f, area);
        MinimumSize = WindowLayout.Minimum(initialScale);
        ClientSize = WindowLayout.Preferred(initialScale, area);
        DpiChanged += (_, e) =>
        {
            MinimumSize = WindowLayout.Minimum(WindowLayout.Scale(e.DeviceDpiNew / 96f, Screen.FromControl(this).WorkingArea.Size));
            BeginInvoke(() => FitWindowToScreen());
        };
        // The first run starts centered; later runs reopen where the window was last closed.
        if (WindowLayout.Restore(preferences.Window, Screen.AllScreens.Select(screen => screen.WorkingArea)) is { } saved)
        { StartPosition = FormStartPosition.Manual; Bounds = saved; startMaximized = preferences.Window!.Maximized; }
        else
        {
            // CenterScreen is not applied reliably to this per-monitor DPI window, so center explicitly.
            var work = startScreen.WorkingArea; StartPosition = FormStartPosition.Manual;
            Location = new(work.Left + (work.Width - Width) / 2, work.Top + (work.Height - Height) / 2);
        }
        LocationChanged += (_, _) => { if (IsHandleCreated && layoutScreen != Screen.FromControl(this).DeviceName) FitWindowToScreen(); };
        KeyPreview = true;
        AllowDrop = true;
        Controls.Add(canvas);
        canvas.Render = (c, w, h) => Render(c, w, h);
        canvas.MouseMove += MouseMoved;
        canvas.MouseDown += MousePressed;
        canvas.MouseUp += MouseReleased;
        canvas.MouseCaptureChanged += (_, _) => ClearPressed();
        Deactivate += (_, _) => ClearPressed();
        VisibleChanged += (_, _) => ClearPressed();
        canvas.MouseLeave += (_, _) => { hovered = null; canvas.Invalidate(); };
        canvas.MouseWheel += MouseScrolled;
        DragEnter += (_, e) => e.Effect = batch is null && !loading && !installingUpdate && e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
        DragDrop += async (_, e) => { if (e.Data?.GetData(DataFormats.FileDrop) is string[] paths) await AddFilesAsync(paths); };
        KeyDown += Keyboard;
        timer.Tick += (_, _) => { if (batch is not null) canvas.Invalidate(); RefreshTray(); };
        timer.Start();
        confirmExit = () => ExitConfirmWindow.Ask(this, batch is not null);
        FormClosing += (_, e) =>
        {
            // Closing the window (X, Alt+F4, taskbar) asks first; tray Exit, updates, tests and Windows shutdown do not.
            if (e.CloseReason == CloseReason.UserClosing && !exitConfirmed && !closeWhenDone)
            {
                if (!confirmExit()) { e.Cancel = true; return; }
                exitConfirmed = true;
            }
            if (batch is not null) { closeWhenDone = true; batch.Cancel(); e.Cancel = true; }
            if (installingUpdate) { closeWhenDone = true; lifetime.Cancel(); e.Cancel = true; }
        };
        FormClosed += (_, _) =>
        {
            if (persistSettings)
            {
                // An AI mode switched off only for missing Vulkan stays the saved preference.
                try { SettingsStore.Save(SettingsStore.Read() with { Upscaling = settings with { Mode = restoreMode ?? settings.Mode }, Window = Placement() }); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        };
        InitializeTrayAndUpdates(checkUpdates);
        Shown += (_, _) => { FitWindowToScreen(); if (startMaximized) ToggleMaximize(); vulkanCheck = CheckVulkanAsync(); };
    }

    // Minimized (tray) and maximized windows store their normal bounds.
    private WindowPlacement Placement()
    {
        var bounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
        return new(bounds.X, bounds.Y, bounds.Width, bounds.Height, WindowState == FormWindowState.Maximized);
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); NativeWindow.Style(Handle); }

    public void CloseWithoutPrompt() { exitConfirmed = true; Close(); }

    protected override void WndProc(ref Message m)
    {
        // A second launch of this program folder asks the running window to come forward.
        if (SingleInstance.ShowMessage != 0 && m.Msg == SingleInstance.ShowMessage) { RestoreFromTray(); return; }
        base.WndProc(ref m);
    }

    private void FitWindowToScreen()
    {
        if (IsDisposed || WindowState != FormWindowState.Normal) return;
        var screen = Screen.FromControl(this);
        layoutScreen = screen.DeviceName;
        var area = screen.WorkingArea;
        MinimumSize = WindowLayout.Minimum(WindowLayout.Scale(DeviceDpi / 96f, area.Size));
        var size = new Size(Math.Min(Width, area.Width), Math.Min(Height, area.Height));
        Bounds = new(Math.Clamp(Left, area.Left, area.Right - size.Width), Math.Clamp(Top, area.Top, area.Bottom - size.Height), size.Width, size.Height);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !resourcesDisposed)
        {
            resourcesDisposed = true; previewVersion++;
            lifetime.Cancel(); batch?.Cancel();
            timer.Dispose(); before?.Dispose(); after?.Dispose();
            foreach (var job in jobs) job.Dispose();
            draw.Dispose(); tray?.Dispose(); Icon?.Dispose(); lifetime.Dispose();
        }
        base.Dispose(disposing);
    }

    private async void PickFiles()
    {
        using var dialog = new OpenFileDialog
        {
            Title = T("업스케일링할 이미지 선택", "Choose images to upscale"), Multiselect = true,
            Filter = T("이미지|*.png;*.jpg;*.jpeg;*.avif;*.webp;*.bmp;*.tif;*.tiff|모든 파일|*.*", "Images|*.png;*.jpg;*.jpeg;*.avif;*.webp;*.bmp;*.tif;*.tiff|All files|*.*"),
            RestoreDirectory = true
        };
        if (dialog.ShowDialog(this) == DialogResult.OK) await AddFilesAsync(dialog.FileNames);
    }

    private void PickOutput()
    {
        if (batch is not null) return;
        using var dialog = new FolderBrowserDialog { Description = T("업스케일 결과를 저장할 폴더 선택", "Choose a folder for upscaled results"), InitialDirectory = settings.OutputDirectory ?? AppPaths.Root, UseDescriptionForTitle = true };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try { settings = settings with { OutputDirectory = AppPaths.EnsureWritable(dialog.SelectedPath) }; SetNotice(T("저장 폴더가 변경되었습니다.", "The save folder was changed.")); }
        catch (Exception ex) { SetNotice(ex.Message, true); }
    }

    private void OpenOutput()
    {
        try
        {
            var dir = AppPaths.EnsureWritable(settings.OutputDirectory ?? AppPaths.Output);
            Directory.CreateDirectory(dir);
            Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { dir }, UseShellExecute = false });
        }
        catch (Exception ex) { SetNotice(ex.Message, true); }
    }

    private void SetNotice(string value, bool error = false) { notice = value.Replace('\n', ' ').Replace('\r', ' '); noticeError = error; canvas.Invalidate(); }
    private bool ModeAvailable(UpscaleMode mode) => !(vulkan.BlocksAi && (settings with { Mode = mode }).UsesAi);

    private async Task CheckVulkanAsync()
    {
        try { var status = await VulkanProbe.DetectAsync(lifetime.Token); if (!IsDisposed) ApplyVulkanStatus(status); }
        catch (OperationCanceledException) { }
    }

    private void ApplyVulkanStatus(VulkanStatus status)
    {
        vulkan = status;
        if (status.BlocksAi)
        {
            var switched = settings.UsesAi && batch is null;
            if (switched) { restoreMode ??= settings.Mode; settings = settings with { Mode = UpscaleMode.Faithful }; }
            SetNotice(status.Detail + (switched ? T(" AI 모드를 끄고 원본 보존으로 바꿨습니다.", " AI modes were turned off and Faithful was selected.") : T(" AI 모드는 사용할 수 없습니다.", " AI modes are unavailable.")) + T(" 그래픽 드라이버 설치 후 다시 실행하세요.", " Install a graphics driver and restart the app."), true);
        }
        else if (restoreMode is { } mode && batch is null) { settings = settings with { Mode = mode }; restoreMode = null; }
        canvas.Invalidate();
    }

    private void CardClicked(ImageJob job) => ChooseCard(job, modifierKeys());

    private void ChooseCard(ImageJob job, Keys keys)
    {
        if (!jobs.Contains(job)) return;
        var from = anchor is null ? -1 : jobs.IndexOf(anchor);
        if (keys.HasFlag(Keys.Shift) && from >= 0)
        {
            var to = jobs.IndexOf(job);
            if (!keys.HasFlag(Keys.Control)) marked.Clear();
            marked.UnionWith(jobs.Skip(Math.Min(from, to)).Take(Math.Abs(to - from) + 1));
        }
        else if (keys.HasFlag(Keys.Control))
        {
            anchor = job;
            // Ctrl+click on a marked card only unmarks it; the preview stays where it is.
            if (marked.Remove(job)) { canvas.Invalidate(); return; }
            marked.Add(job);
        }
        else { marked.Clear(); marked.Add(job); anchor = job; }
        if (batch is null && !loading)
        {
            if (job.Error is not null) SetNotice(job.Error, true);
            else if (TargetIssue(job) is { } issue) SetNotice(issue, true);
            else if (noticeError) SetNotice(Path.GetFileName(job.Path) + " · " + job.StatusText);
        }
        _ = SelectAsync(job);
    }

    private void MarkAll()
    {
        if (jobs.Count == 0) return;
        marked.UnionWith(jobs); canvas.Invalidate();
    }

    private void RemoveMarked() => RemoveJobs(jobs.Where(marked.Contains).ToArray());

    // Removes cards from the queue only; source images and saved results stay on disk.
    private void RemoveJobs(IReadOnlyList<ImageJob> targets)
    {
        if (batch is not null || loading || targets.Count == 0) return;
        var removing = targets.ToHashSet();
        if (jobs.Count(removing.Contains) != removing.Count) return;
        var start = selected is null ? -1 : jobs.IndexOf(selected);
        var next = selected is null || !removing.Contains(selected) ? selected
            : jobs.Skip(start + 1).FirstOrDefault(j => !removing.Contains(j)) ?? jobs.Take(start).LastOrDefault(j => !removing.Contains(j));
        jobs.RemoveAll(removing.Contains);
        marked.ExceptWith(removing);
        foreach (var job in removing) job.Dispose();
        if (anchor is not null && removing.Contains(anchor)) anchor = next;
        var message = removing.Count == 1 ? T($"{Path.GetFileName(targets[0].Path)}을(를) 목록에서 뺐습니다. 원본 파일은 그대로입니다.", $"Removed {Path.GetFileName(targets[0].Path)} from the list. The original file is untouched.") : T($"{removing.Count}개 이미지를 목록에서 뺐습니다. 원본 파일은 그대로입니다.", $"Removed {removing.Count} images from the list. The original files are untouched.");
        if (jobs.Count == 0)
        {
            previewVersion++; previewLoading = previewFailed = false; before?.Dispose(); before = null; after?.Dispose(); after = null;
            selected = anchor = null; scroll = 0; SetNotice(message + T(" 새 이미지를 추가해 주세요.", " Add new images."));
            return;
        }
        if (next != selected && next is not null)
        {
            if (marked.Count == 0) marked.Add(next);
            _ = SelectAsync(next);
        }
        SetNotice(message);
    }

    private void ChangeMode(UpscaleMode mode)
    {
        if (batch is not null || !ModeAvailable(mode)) return;
        settings = settings with { Mode = mode }; restoreMode = null;
        SetNotice(mode switch { UpscaleMode.Faithful => T("원본 보존 · 디테일 추정 없이 선형 색공간 Lanczos 확대", "Faithful · linear-light Lanczos resize with no guessed detail"), UpscaleMode.PixelArt => T("픽셀아트 · 픽셀과 투명도 경계를 정수 배율로 유지", "Pixel art · integer scaling keeps pixel and transparency edges"), _ => T("AI 복원 · Vulkan GPU로 디테일을 복원합니다.", "AI restore · rebuilds detail on your Vulkan GPU.") });
    }

    public void SaveScreenshot(string path, int renderWidth = 1260, int renderHeight = 820, float scale = 1)
    {
        AppPaths.EnsureInside(path);
        using var surface = SKSurface.Create(new SKImageInfo(renderWidth, renderHeight));
        Render(surface.Canvas, renderWidth, renderHeight, scale);
        using var image = surface.Snapshot(); using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        using var file = File.Create(path); data.SaveTo(file);
    }
}
