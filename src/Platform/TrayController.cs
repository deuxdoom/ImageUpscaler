namespace ImageUpscaler.Platform;

public sealed class TrayController : IDisposable
{
    private readonly NotifyIcon icon;
    private readonly ContextMenuStrip menu;
    private readonly Action restore;
    private readonly Bitmap githubIcon;
    internal ToolStripMenuItem RepositoryItem { get; }
    internal ContextMenuStrip Menu => menu;
    // Replaceable so tests can record notices instead of showing Windows notifications.
    internal Action<string, string> Notifier { get; set; }
    public bool Visible => icon.Visible;
    public TrayController(Icon brand, Action restore, Action update, Action quit, Action repository)
    {
        this.restore = restore;
        menu = new ContextMenuStrip { BackColor = TrayMenuRenderer.Background, ForeColor = TrayMenuRenderer.Text, ShowImageMargin = true, Renderer = new TrayMenuRenderer() };
        var iconSize = Math.Max(16, (int)(16 * menu.DeviceDpi / 96f));
        menu.ImageScalingSize = new Size(iconSize, iconSize);
        githubIcon = MenuIcon.Load("github", iconSize);
        menu.Items.Add(T("ImageUpscaler 열기", "Open ImageUpscaler"), null, (_, _) => restore());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(T("업데이트 확인", "Check for updates"), null, (_, _) => update());
        RepositoryItem = (ToolStripMenuItem)menu.Items.Add(T("GitHub 저장소", "GitHub repository"), githubIcon, (_, _) => repository());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(T("종료", "Exit"), null, (_, _) => quit());
        icon = new NotifyIcon { Icon = brand, Text = "ImageUpscaler", ContextMenuStrip = menu, Visible = true };
        icon.DoubleClick += (_, _) => restore();
        Notifier = (title, text) => icon.ShowBalloonTip(4000, title, text, ToolTipIcon.Info);
    }
    public void Restore() => restore();
    public void Notify(string title, string text) => Notifier(title, text);
    public void SetStatus(string? text) => icon.Text = string.IsNullOrWhiteSpace(text) ? "ImageUpscaler" : ("ImageUpscaler · " + text)[..Math.Min(63, ("ImageUpscaler · " + text).Length)];
    public void Dispose() { icon.Visible = false; icon.Dispose(); menu.Dispose(); githubIcon.Dispose(); }
}
