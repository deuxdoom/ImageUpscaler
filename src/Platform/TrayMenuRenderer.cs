namespace ImageUpscaler.Platform;

// The default professional renderer paints the image margin with light system gradients,
// which leaves a white column behind the light Octicon on the dark tray menu.
internal sealed class TrayMenuRenderer() : ToolStripProfessionalRenderer(new TrayMenuColors())
{
    public static readonly Color Background = Color.FromArgb(23, 26, 33);
    public static readonly Color Raised = Color.FromArgb(32, 36, 45);
    public static readonly Color Border = Color.FromArgb(43, 48, 59);
    public static readonly Color Text = Color.FromArgb(239, 241, 246);
    public static readonly Color Muted = Color.FromArgb(153, 158, 175);

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = e.Item.Enabled ? Text : Muted;
        base.OnRenderItemText(e);
    }

    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
    {
        var y = e.Item.ContentRectangle.Height / 2;
        using var pen = new Pen(Border);
        e.Graphics.DrawLine(pen, 8, y, e.Item.Width - 8, y);
    }

    private sealed class TrayMenuColors : ProfessionalColorTable
    {
        public TrayMenuColors() => UseSystemColors = false;
        public override Color ToolStripDropDownBackground => Background;
        public override Color ImageMarginGradientBegin => Background;
        public override Color ImageMarginGradientMiddle => Background;
        public override Color ImageMarginGradientEnd => Background;
        public override Color MenuBorder => Border;
        public override Color MenuItemBorder => Raised;
        public override Color MenuItemSelected => Raised;
        public override Color MenuItemSelectedGradientBegin => Raised;
        public override Color MenuItemSelectedGradientEnd => Raised;
        public override Color MenuItemPressedGradientBegin => Raised;
        public override Color MenuItemPressedGradientEnd => Raised;
        public override Color CheckBackground => Raised;
        public override Color CheckSelectedBackground => Raised;
        public override Color CheckPressedBackground => Raised;
        public override Color SeparatorDark => Border;
        public override Color SeparatorLight => Background;
    }
}
