using System.Drawing.Drawing2D;

namespace LimitMonitor;

internal sealed class FluentMenuRenderer : ToolStripProfessionalRenderer
{
    private readonly FluentTheme theme;

    private FluentMenuRenderer(FluentTheme theme) : base(new FluentMenuColorTable(theme))
    {
        this.theme = theme;
        RoundedEdges = true;
    }

    public static void ApplyTo(ContextMenuStrip menu, FluentTheme theme, FluentFonts fonts)
    {
        menu.Renderer = new FluentMenuRenderer(theme);
        menu.Font = fonts.Menu;
        menu.BackColor = theme.MenuBackground;
        menu.ForeColor = theme.TextPrimary;
        menu.ShowImageMargin = true;
        menu.ShowCheckMargin = false;
        menu.Padding = new Padding(2, 4, 2, 4);

        foreach (ToolStripItem item in menu.Items)
        {
            item.ForeColor = theme.TextPrimary;
            item.Font = fonts.Menu;
            if (item is ToolStripMenuItem menuItem)
                menuItem.Padding = new Padding(4, 5, 10, 5);
        }
    }

    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
    {
        e.Graphics.Clear(theme.MenuBackground);
    }

    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        using var pen = new Pen(theme.MenuBorder, 1f);
        var rect = new Rectangle(0, 0, e.AffectedBounds.Width - 1, e.AffectedBounds.Height - 1);
        e.Graphics.DrawRectangle(pen, rect);
    }

    protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
    {
    }

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        if (!e.Item.Selected || !e.Item.Enabled)
            return;

        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        var rect = new RectangleF(4f, 1f, e.Item.Width - 9f, e.Item.Height - 3f);
        using var path = FluentDrawing.CreateRoundedRect(rect, 4f);
        using var brush = new SolidBrush(theme.MenuHover);
        g.FillPath(brush, path);
    }

    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        var box = e.ImageRectangle;
        var cx = box.Left + box.Width / 2f;
        var cy = box.Top + box.Height / 2f;

        using var pen = new Pen(theme.AccentText, 1.8f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round
        };

        var p1 = new PointF(cx - 4.2f, cy + 0.2f);
        var p2 = new PointF(cx - 1.2f, cy + 3.2f);
        var p3 = new PointF(cx + 4.5f, cy - 3.0f);
        g.DrawLines(pen, [p1, p2, p3]);
    }

    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
    {
        var y = e.Item.Height / 2;
        using var pen = new Pen(theme.MenuSeparator, 1f);
        e.Graphics.DrawLine(pen, 10, y, e.Item.Width - 10, y);
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = e.Item.Enabled ? theme.TextPrimary : theme.DisabledText;
        base.OnRenderItemText(e);
    }

    private sealed class FluentMenuColorTable(FluentTheme theme) : ProfessionalColorTable
    {
        public override Color MenuBorder => theme.MenuBorder;
        public override Color MenuItemBorder => theme.MenuHover;
        public override Color MenuItemSelected => theme.MenuHover;
        public override Color MenuItemSelectedGradientBegin => theme.MenuHover;
        public override Color MenuItemSelectedGradientEnd => theme.MenuHover;
        public override Color MenuStripGradientBegin => theme.MenuBackground;
        public override Color MenuStripGradientEnd => theme.MenuBackground;
        public override Color ToolStripDropDownBackground => theme.MenuBackground;
        public override Color ImageMarginGradientBegin => theme.MenuBackground;
        public override Color ImageMarginGradientMiddle => theme.MenuBackground;
        public override Color ImageMarginGradientEnd => theme.MenuBackground;
        public override Color SeparatorDark => theme.MenuSeparator;
        public override Color SeparatorLight => theme.MenuSeparator;
    }
}
