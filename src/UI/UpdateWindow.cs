using ImageUpscaler.Core;
using ImageUpscaler.Platform;
using ImageUpscaler.Updates;
using SkiaSharp;
using NativeWindow = ImageUpscaler.Platform.NativeWindow;

namespace ImageUpscaler.UI;

public sealed class UpdateWindow : Form
{
    private readonly CanvasControl canvas = new();
    private readonly Drawing draw = new();
    private readonly System.Windows.Forms.Timer countdown = new() { Interval = 1000 };
    private string title = T("업데이트 준비", "Preparing update");
    private string message = T("공식 GitHub 릴리스의 SHA256으로 검증합니다.", "Verifying with the official GitHub release SHA256.");
    private double progress;
    private bool busy = true;
    private readonly bool cancellable;
    public event Action? CancelRequested;
    private int remaining;
    public int Result { get; private set; } = 1;

    public UpdateWindow(string tag, bool cancellable = false)
    {
        this.cancellable = cancellable;
        AutoScaleMode = AutoScaleMode.None;
        Text = T("ImageUpscaler 업데이트", "ImageUpscaler update"); FormBorderStyle = FormBorderStyle.None;
        var scale = DeviceDpi / 96f; ClientSize = new((int)(510 * scale), (int)(292 * scale));
        StartPosition = FormStartPosition.CenterScreen; BackColor = Color.FromArgb(16, 18, 23);
        Icon = new Icon(Path.Combine(AppPaths.Assets, "branding", "app.ico"));
        Controls.Add(canvas);
        canvas.Render = (c, w, h) =>
        {
            var dpi = DeviceDpi / 96f; var width = w / dpi; var height = h / dpi;
            c.Clear(Theme.Background); c.Scale(dpi); draw.Canvas = c;
            draw.Brand(new(24, 23, 68, 67));
            draw.Text("ImageUpscaler", 82, 43, 17, strong: true);
            draw.Text(tag + T("  ·  공식 업데이트", "  ·  official update"), 82, 63, 11, Theme.Muted);
            draw.Line(24, 87, width - 24, 87, Theme.Border);
            draw.Text(title, 27, 125, 21, strong: true);
            draw.Text(draw.Ellipsis(message, width - 54, 12), 27, 155, 12, Result == 0 ? Theme.Mint : Theme.Muted);
            draw.Rect(new(27, 181, width - 27, 188), Theme.Raised, 4);
            if (progress > 0) draw.SignatureGradient(new(27, 181, 27 + (width - 54) * (float)progress, 188), 4);
            draw.Text(remaining > 0 ? T($"{remaining}초 후 이 창이 자동으로 닫힙니다.", $"This window closes in {remaining}s.") : T("검증 → 교체 → 새 앱 시작 → 이전 파일 삭제", "Verify → replace → start new app → delete old file"), 27, 232, 11, Theme.Muted);
            if (!busy || cancellable) { draw.Rect(new(width - 88, height - 57, width - 24, height - 24), Theme.Raised, 8); draw.CenterText(busy ? T("취소", "Cancel") : T("닫기", "Close"), new(width - 88, height - 57, width - 24, height - 24), 12); }
        };
        canvas.MouseDown += (_, e) =>
        {
            if ((!busy || cancellable) && e.X > ClientSize.Width - 88 * DeviceDpi / 96f && e.Y > ClientSize.Height - 57 * DeviceDpi / 96f)
            { if (busy) CancelRequested?.Invoke(); else Close(); }
            else if (e.Y < 87 * DeviceDpi / 96f) NativeWindow.Drag(Handle);
        };
        FormClosing += (_, e) => { if (busy) { e.Cancel = true; if (cancellable) CancelRequested?.Invoke(); } };
        countdown.Tick += (_, _) => { if (--remaining <= 0) { countdown.Stop(); Close(); } else canvas.Invalidate(); };
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); NativeWindow.Style(Handle); }
    protected override void Dispose(bool disposing)
    {
        if (disposing) { countdown.Dispose(); draw.Dispose(); Icon?.Dispose(); }
        base.Dispose(disposing);
    }
    public async Task RunHelperAsync(UpdatePlan plan)
    {
        try
        {
            var reporter = new Progress<UpscaleProgress>(p => { progress = p.Fraction; title = p.Message; canvas.Invalidate(); });
            await Task.Run(() => UpdateTransaction.ApplyAsync(plan, reporter));
            Result = 0; title = T("업데이트 완료", "Update complete"); message = T("새 프로그램이 실행되었습니다. 이전 파일을 삭제했습니다.", "The new version is running. The old file was deleted."); progress = 1;
        }
        catch (Exception ex) { title = T("업데이트를 완료하지 못했습니다", "The update could not be completed"); message = ex.Message; }
        busy = false;
        if (Result == 0 || Environment.GetEnvironmentVariable("IMAGEUPSCALER_UPDATE_TEST") == "1")
        { remaining = 5; countdown.Start(); }
        canvas.Invalidate();
    }

    public void Report(UpscaleProgress state) { if (IsDisposed) return; title = state.Message; progress = state.Fraction; canvas.Invalidate(); }
    public void Failed(string error) { if (IsDisposed) return; title = T("업데이트 확인 필요", "Update needs attention"); message = error; busy = false; canvas.Invalidate(); }
    public void CompleteTransfer() { if (IsDisposed) return; busy = false; Close(); }
}
