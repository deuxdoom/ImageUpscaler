using ImageUpscaler.Platform;
using NativeWindow = ImageUpscaler.Platform.NativeWindow;
using SkiaSharp;

namespace ImageUpscaler.UI;

public sealed partial class MainWindow
{
    private void MouseMoved(object? sender, MouseEventArgs e)
    {
        var point = new SKPoint(e.X / dpi, e.Y / dpi);
        if (dragSplit) { split = Math.Clamp((point.X - previewBounds.Left) / previewBounds.Width, .02f, .98f); canvas.Invalidate(); return; }
        if (dragPan) { pan += point - lastMouse; ClampPan(); lastMouse = point; canvas.Invalidate(); return; }
        var target = hits.LastOrDefault(h => h.Enabled && h.Bounds.Contains(point));
        var next = target?.Id;
        if (hovered != next) { hovered = next; canvas.Invalidate(); }
        var nearSplit = after is not null && previewBounds.Contains(point) && Math.Abs(point.X - previewBounds.Left - previewBounds.Width * split) < 20;
        canvas.Cursor = nearSplit ? Cursors.VSplit : target is not null ? Cursors.Hand : zoom > 1 && previewBounds.Contains(point) ? Cursors.SizeAll : Cursors.Default;
    }

    private void MousePressed(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        canvas.Focus();
        var point = new SKPoint(e.X / dpi, e.Y / dpi);
        if (WindowState != FormWindowState.Maximized)
        {
            const int edge = 6;
            var left = point.X < edge; var right = point.X > width - edge;
            var top = point.Y < edge; var bottom = point.Y > height - edge;
            var hit = top && left ? 13 : top && right ? 14 : bottom && left ? 16 : bottom && right ? 17 : left ? 10 : right ? 11 : top ? 12 : bottom ? 15 : 0;
            if (hit != 0) { NativeWindow.Resize(Handle, hit); return; }
        }
        var target = hits.LastOrDefault(h => h.Enabled && h.Bounds.Contains(point));
        // Mouse clicks highlight only while pressed; the keyboard focus ring appears after Tab.
        if (target is not null) { canvas.Capture = true; focused = pressed = target.Id; focusVisible = false; canvas.Invalidate(); target.Action(); return; }
        if (point.Y < 72)
        {
            if (e.Clicks == 2) ToggleMaximize(); else NativeWindow.Drag(Handle);
            return;
        }
        if (after is not null && previewBounds.Contains(point) && Math.Abs(point.X - previewBounds.Left - previewBounds.Width * split) < 20)
        { dragSplit = true; canvas.Capture = true; }
        else if (before is not null && zoom > 1 && previewBounds.Contains(point))
        { dragPan = true; lastMouse = point; canvas.Capture = true; }
    }

    private void MouseReleased(object? sender, MouseEventArgs e)
    {
        dragSplit = dragPan = false; canvas.Capture = false;
        ClearPressed();
    }

    private void ClearPressed()
    {
        dragSplit = dragPan = false;
        if (canvas.Capture) canvas.Capture = false;
        if (pressed is null || IsDisposed) return;
        pressed = null; canvas.Invalidate();
    }

    private float PreviewFit() => Math.Min(previewBounds.Width / before!.Width, previewBounds.Height / before.Height) * .91f;

    private void ClampPan()
    {
        if (before is null || zoom <= 1) { pan = default; return; }
        var scale = PreviewFit() * zoom;
        var x = Math.Max(0, (before.Width * scale - previewBounds.Width) / 2);
        var y = Math.Max(0, (before.Height * scale - previewBounds.Height) / 2);
        pan = new(Math.Clamp(pan.X, -x, x), Math.Clamp(pan.Y, -y, y));
    }

    private void MouseScrolled(object? sender, MouseEventArgs e)
    {
        var point = new SKPoint(e.X / dpi, e.Y / dpi);
        if (point.X < 238) scroll += e.Delta < 0 ? 1 : -1;
        else if (before is not null && previewBounds.Contains(point))
        {
            var previous = zoom;
            zoom = Math.Clamp(zoom * (e.Delta > 0 ? 1.15f : 1 / 1.15f), 1, 12);
            var ratio = zoom / previous;
            pan = new(pan.X * ratio + (point.X - previewBounds.MidX) * (1 - ratio),
                pan.Y * ratio + (point.Y - previewBounds.MidY) * (1 - ratio));
            ClampPan();
        }
        canvas.Invalidate();
    }

    private void ToggleMaximize()
    {
        MaximizedBounds = Screen.FromControl(this).WorkingArea;
        WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
    }

    private void Keyboard(object? sender, KeyEventArgs e)
    {
        if (e.Control && e.KeyCode == Keys.O) { if (batch is null && !loading) PickFiles(); e.Handled = true; }
        else if (e.Control && e.KeyCode == Keys.A) { MarkAll(); e.Handled = true; }
        else if (e.KeyCode == Keys.Delete) { RemoveMarked(); e.Handled = true; }
        else if (e.KeyCode == Keys.Escape) { if (loading) StopImport(); else batch?.Cancel(); e.Handled = true; }
        else if (e.KeyCode is Keys.Up or Keys.Down or Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown)
        { NavigateLibrary(e.KeyData); e.Handled = true; }
        else if (e.KeyCode == Keys.F11) { ToggleMaximize(); e.Handled = true; }
        else if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
        {
            var hit = focusVisible ? hits.FirstOrDefault(h => h.Id == focused && h.Enabled) : null;
            if (hit is not null) hit.Action(); else if (!focusVisible && e.KeyCode == Keys.Enter) _ = StartBatchAsync();
            e.Handled = true;
        }
        else if (e.KeyCode == Keys.Tab)
        {
            var enabled = hits.Where(h => h.Enabled).ToArray();
            if (enabled.Length == 0) return;
            var index = Array.FindIndex(enabled, h => h.Id == focused);
            index = index < 0 ? e.Shift ? enabled.Length - 1 : 0 : (index + (e.Shift ? -1 : 1) + enabled.Length) % enabled.Length;
            focused = enabled[index].Id; focusVisible = true; canvas.Invalidate(); e.Handled = true;
        }
        else if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right)
        {
            if (after is not null) { split = Math.Clamp(split + (e.KeyCode == Keys.Right ? .05f : -.05f), .02f, .98f); canvas.Invalidate(); }
            e.Handled = true;
        }
    }

    protected override bool ProcessDialogKey(Keys keyData)
    {
        if ((keyData & Keys.KeyCode) is Keys.Tab or Keys.Up or Keys.Down or Keys.Left or Keys.Right
            or Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown or Keys.Enter or Keys.Escape)
        { Keyboard(this, new KeyEventArgs(keyData)); return true; }
        return base.ProcessDialogKey(keyData);
    }
}
