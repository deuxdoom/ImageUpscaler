using ImageUpscaler.Core;
using SkiaSharp;
using NativeWindow = ImageUpscaler.Platform.NativeWindow;

namespace ImageUpscaler.UI;

// Exit confirmation drawn like the main window. The size follows the measured text, so no line is clipped.
public sealed class ExitConfirmWindow : Form
{
    private const float SideMargin = 40, MinimumWidth = 400, ButtonHeight = 38, ButtonGap = 10, TitleSize = 17, BodySize = 13;
    private readonly CanvasControl canvas = new();
    private readonly Drawing draw = new();
    private readonly List<HitTarget> hits = [];
    private readonly string title = T("ImageUpscaler를 종료할까요?", "Quit ImageUpscaler?");
    private readonly string[] lines;
    private readonly string cancelText = T("취소", "Cancel"), quitText = T("종료", "Quit");
    private readonly float buttonWidth;
    private string? hovered;
    private string focused = "quit";
    private bool focusVisible;
    internal float LogicalWidth { get; }
    internal float LogicalHeight { get; }

    public ExitConfirmWindow(bool working)
    {
        lines = (working
            ? T("진행 중인 업스케일을 취소하고 종료합니다.\n이미 저장된 결과 파일은 그대로 남습니다.", "The running upscale will be cancelled.\nResults that were already saved are kept.")
            : T("종료하지 않고 트레이에서 계속 실행하려면\n최소화(_) 버튼을 누르세요.", "To keep it running in the tray instead,\nuse the minimize (_) button.")).Split('\n');
        buttonWidth = Math.Max(112, Math.Max(draw.Measure(cancelText, BodySize, true), draw.Measure(quitText, BodySize, true)) + 48);
        var text = Math.Max(draw.Measure(title, TitleSize, true), lines.Max(line => draw.Measure(line, BodySize)));
        LogicalWidth = MathF.Ceiling(Math.Max(MinimumWidth, Math.Max(text, buttonWidth * 2 + ButtonGap) + SideMargin * 2));
        LogicalHeight = ButtonsTop + ButtonHeight + 28;
        AutoScaleMode = AutoScaleMode.None;
        Text = title; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; KeyPreview = true;
        StartPosition = FormStartPosition.CenterParent; BackColor = Color.FromArgb(23, 26, 33);
        var scale = DeviceDpi / 96f; ClientSize = new((int)MathF.Ceiling(LogicalWidth * scale), (int)MathF.Ceiling(LogicalHeight * scale));
        Controls.Add(canvas);
        canvas.Render = (c, w, h) => Render(c, w, DeviceDpi / 96f);
        canvas.MouseMove += (_, e) =>
        {
            var next = HitAt(e.Location)?.Id;
            if (next != hovered) { hovered = next; canvas.Invalidate(); }
            canvas.Cursor = next is null ? Cursors.Default : Cursors.Hand;
        };
        canvas.MouseLeave += (_, _) => { hovered = null; canvas.Invalidate(); };
        canvas.MouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Left) return;
            if (HitAt(e.Location) is { } hit) { focusVisible = false; hit.Action(); }
            else NativeWindow.Drag(Handle);
        };
    }

    private float ButtonsTop => 128 + lines.Length * 22 + 28;

    public static bool Ask(IWin32Window owner, bool working)
    {
        using var dialog = new ExitConfirmWindow(working);
        return dialog.ShowDialog(owner) == DialogResult.OK;
    }

    private void Render(SKCanvas c, int pixelsWide, float dpi)
    {
        var width = pixelsWide / dpi;
        c.Clear(Theme.Panel); c.Save(); c.Scale(dpi); draw.Canvas = c; hits.Clear();
        draw.Brand(new(width / 2 - 22, 32, width / 2 + 22, 76));
        draw.CenterText(title, new(0, 94, width, 120), TitleSize, strong: true);
        for (var i = 0; i < lines.Length; i++) draw.CenterText(lines[i], new(0, 128 + i * 22, width, 150 + i * 22), BodySize, Theme.Muted);
        var top = ButtonsTop;
        Button("cancel", new(width / 2 - ButtonGap / 2 - buttonWidth, top, width / 2 - ButtonGap / 2, top + ButtonHeight), cancelText, false, () => Finish(DialogResult.Cancel));
        Button("quit", new(width / 2 + ButtonGap / 2, top, width / 2 + ButtonGap / 2 + buttonWidth, top + ButtonHeight), quitText, true, () => Finish(DialogResult.OK));
        c.Restore();
    }

    private void Button(string id, SKRect rect, string text, bool primary, Action action)
    {
        var hover = hovered == id;
        if (primary) { draw.Rect(rect, Theme.Accent, 10); draw.SignatureGradient(rect, 10); if (hover) draw.Rect(rect, SKColors.White.WithAlpha(28), 10); }
        else draw.Rect(rect, hover ? Theme.Border : Theme.Raised, 10);
        draw.CenterText(text, rect, BodySize, primary ? Theme.Background : Theme.Text, true);
        if (focusVisible && focused == id) draw.Rect(rect.InflateCopy(3), Theme.Mint, 12, true, 1.5f);
        hits.Add(new(id, rect, action));
    }

    private HitTarget? HitAt(Point location)
    {
        var dpi = DeviceDpi / 96f; var point = new SKPoint(location.X / dpi, location.Y / dpi);
        return hits.LastOrDefault(hit => hit.Bounds.Contains(point));
    }

    private void Finish(DialogResult result) { DialogResult = result; Close(); }

    internal void Press(Keys key)
    {
        switch (key)
        {
            case Keys.Escape: Finish(DialogResult.Cancel); break;
            case Keys.Enter or Keys.Space: Finish(focused == "quit" ? DialogResult.OK : DialogResult.Cancel); break;
            case Keys.Tab or Keys.Left or Keys.Right: focused = focused == "quit" ? "cancel" : "quit"; focusVisible = true; canvas.Invalidate(); break;
        }
    }

    protected override bool ProcessDialogKey(Keys keyData)
    {
        var key = keyData & Keys.KeyCode;
        if (key is Keys.Escape or Keys.Enter or Keys.Space or Keys.Tab or Keys.Left or Keys.Right) { Press(key); return true; }
        return base.ProcessDialogKey(keyData);
    }

    internal bool TextFits()
    {
        var inner = LogicalWidth - SideMargin * 2 + .5f;
        return draw.Measure(title, TitleSize, true) <= inner && lines.All(line => draw.Measure(line, BodySize) <= inner) &&
            Math.Max(draw.Measure(cancelText, BodySize, true), draw.Measure(quitText, BodySize, true)) <= buttonWidth - 24;
    }

    internal void SaveScreenshot(string path, float scale = 2)
    {
        AppPaths.EnsureInside(path);
        using var surface = SKSurface.Create(new SKImageInfo((int)MathF.Ceiling(LogicalWidth * scale), (int)MathF.Ceiling(LogicalHeight * scale)));
        Render(surface.Canvas, (int)MathF.Ceiling(LogicalWidth * scale), scale);
        using var image = surface.Snapshot(); using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        using var file = File.Create(path); data.SaveTo(file);
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); NativeWindow.Style(Handle); }
    protected override void Dispose(bool disposing)
    {
        if (disposing) draw.Dispose();
        base.Dispose(disposing);
    }
}
