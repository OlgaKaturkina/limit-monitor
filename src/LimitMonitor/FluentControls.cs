using System.Drawing.Drawing2D;

namespace LimitMonitor;

internal static class FluentDrawing
{
    public static GraphicsPath CreateRoundedRect(RectangleF bounds, float radius)
    {
        var path = new GraphicsPath();
        if (bounds.Width <= 0 || bounds.Height <= 0)
            return path;

        var clamped = Math.Min(radius, Math.Min(bounds.Width, bounds.Height) / 2f);
        if (clamped <= 0.5f)
        {
            path.AddRectangle(bounds);
            return path;
        }

        var d = clamped * 2f;
        path.AddArc(bounds.Left, bounds.Top, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Top, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}

internal sealed class FluentCard : Panel
{
    private FluentTheme theme;
    private bool isHovered;

    public FluentTheme Theme
    {
        get => theme;
        set
        {
            theme = value;
            SyncChildBackColors();
            Invalidate();
        }
    }

    public int CornerRadius { get; set; } = 8;
    public bool EnableHover { get; set; } = true;

    public Color CurrentFillColor => EnableHover && isHovered ? theme.CardHoverBackground : theme.CardBackground;

    public FluentCard(FluentTheme theme)
    {
        this.theme = theme;
        SetStyle(ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.ResizeRedraw |
                 ControlStyles.UserPaint, true);
        DoubleBuffered = false;
        UpdateStyles();
    }

    protected override void OnControlAdded(ControlEventArgs e)
    {
        base.OnControlAdded(e);
        if (e.Control is null)
            return;

        SyncChildBackColor(e.Control);
        e.Control.MouseEnter += OnChildMouseEnter;
        e.Control.MouseLeave += OnChildMouseLeave;
    }

    protected override void OnControlRemoved(ControlEventArgs e)
    {
        base.OnControlRemoved(e);
        if (e.Control is null)
            return;

        e.Control.MouseEnter -= OnChildMouseEnter;
        e.Control.MouseLeave -= OnChildMouseLeave;
    }

    private void OnChildMouseEnter(object? sender, EventArgs e) => UpdateHoverState(true);

    private void OnChildMouseLeave(object? sender, EventArgs e)
    {
        if (!IsPointerInside())
            UpdateHoverState(false);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        UpdateHoverState(true);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (!IsPointerInside())
            UpdateHoverState(false);
    }

    private bool IsPointerInside()
    {
        if (!IsHandleCreated)
            return false;

        var pt = PointToClient(Cursor.Position);
        return ClientRectangle.Contains(pt);
    }

    private void UpdateHoverState(bool hovered)
    {
        if (!EnableHover)
            hovered = false;

        if (isHovered == hovered)
            return;

        isHovered = hovered;
        SyncChildBackColors();
        Invalidate();
    }

    private void SyncChildBackColors()
    {
        var fill = CurrentFillColor;
        foreach (Control child in Controls)
            SyncChildBackColor(child, fill);
    }

    private void SyncChildBackColor(Control child) => SyncChildBackColor(child, CurrentFillColor);

    private static void SyncChildBackColor(Control child, Color fill)
    {
        if (child.BackColor != fill)
            child.BackColor = fill;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        e.Graphics.Clear(theme.WindowBackground);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width <= 2 || Height <= 2)
            return;

        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        var radius = LogicalToDeviceUnits(CornerRadius);
        var bounds = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);

        using var path = FluentDrawing.CreateRoundedRect(bounds, radius);
        using (var fillBrush = new SolidBrush(CurrentFillColor))
            g.FillPath(fillBrush, path);

        using (var borderPen = new Pen(theme.CardBorder, 1f))
            g.DrawPath(borderPen, path);

        if (theme.IsDark && Width > radius * 2 + 4)
        {
            using var highlightPen = new Pen(theme.CardTopHighlight, 1f);
            var inset = Math.Max(4f, radius * 0.65f);
            g.DrawLine(highlightPen, inset, 1.5f, Width - inset - 1f, 1.5f);
        }
    }
}

internal sealed class FluentProgressBar : Control
{
    private FluentTheme theme;
    private int? percentage;
    private Color fillColor;

    public FluentTheme Theme
    {
        get => theme;
        set
        {
            theme = value;
            Invalidate();
        }
    }

    public int? Percentage
    {
        get => percentage;
        set
        {
            var clamped = value is { } v ? Math.Clamp(v, 0, 100) : (int?)null;
            if (percentage == clamped)
                return;

            percentage = clamped;
            Invalidate();
        }
    }

    public Color FillColor
    {
        get => fillColor;
        set
        {
            if (fillColor == value)
                return;

            fillColor = value;
            Invalidate();
        }
    }

    public FluentProgressBar(FluentTheme theme)
    {
        this.theme = theme;
        fillColor = theme.StatusGood;
        SetStyle(ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.ResizeRedraw |
                 ControlStyles.UserPaint, true);
        DoubleBuffered = false;
        TabStop = false;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var bg = Parent is FluentCard card ? card.CurrentFillColor : BackColor;
        e.Graphics.Clear(bg);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width <= 1 || Height <= 1)
            return;

        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        var trackRect = new RectangleF(0f, 0f, Width - 0.5f, Height - 0.5f);
        var radius = trackRect.Height / 2f;

        using (var trackPath = FluentDrawing.CreateRoundedRect(trackRect, radius))
        using (var trackBrush = new SolidBrush(theme.ProgressTrack))
        {
            g.FillPath(trackBrush, trackPath);
        }

        if (percentage is > 0)
        {
            var rawFillWidth = trackRect.Width * (percentage.Value / 100f);
            var fillWidth = Math.Clamp(rawFillWidth, trackRect.Height, trackRect.Width);
            var fillRect = new RectangleF(0f, 0f, fillWidth, trackRect.Height);
            using var fillPath = FluentDrawing.CreateRoundedRect(fillRect, radius);
            using var fillBrush = new SolidBrush(fillColor);
            g.FillPath(fillBrush, fillPath);
        }
    }
}

internal sealed class FluentStatusDot : Control
{
    private Color dotColor;

    public Color DotColor
    {
        get => dotColor;
        set
        {
            if (dotColor == value)
                return;

            dotColor = value;
            Invalidate();
        }
    }

    public FluentStatusDot(Color initialColor)
    {
        dotColor = initialColor;
        SetStyle(ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.ResizeRedraw |
                 ControlStyles.UserPaint, true);
        DoubleBuffered = false;
        TabStop = false;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var bg = Parent is FluentCard card ? card.CurrentFillColor : BackColor;
        e.Graphics.Clear(bg);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        var outerSize = Math.Min(Width, Height) - 1f;
        if (outerSize <= 2f)
            return;

        var cx = Width / 2f;
        var cy = Height / 2f;

        var ringDiameter = outerSize;
        var ringRect = new RectangleF(cx - ringDiameter / 2f, cy - ringDiameter / 2f, ringDiameter, ringDiameter);
        using (var ringBrush = new SolidBrush(Color.FromArgb(46, dotColor)))
            g.FillEllipse(ringBrush, ringRect);

        var dotDiameter = Math.Max(4f, outerSize * 0.62f);
        var dotRect = new RectangleF(cx - dotDiameter / 2f, cy - dotDiameter / 2f, dotDiameter, dotDiameter);
        using (var dotBrush = new SolidBrush(dotColor))
            g.FillEllipse(dotBrush, dotRect);
    }
}

internal sealed class FluentSectionHeader : Panel
{
    private FluentTheme theme;
    private FluentFonts fonts;
    private readonly string iconGlyph;
    private readonly Label titleLabel;

    public string Title
    {
        get => titleLabel.Text;
        set => titleLabel.Text = value;
    }

    public FluentTheme Theme
    {
        get => theme;
        set
        {
            theme = value;
            BackColor = theme.WindowBackground;
            titleLabel.BackColor = theme.WindowBackground;
            titleLabel.ForeColor = theme.TextPrimary;
            Invalidate();
        }
    }

    public FluentFonts Fonts
    {
        get => fonts;
        set
        {
            fonts = value;
            titleLabel.Font = fonts.SectionTitle;
            LayoutLabel();
            Invalidate();
        }
    }

    public FluentSectionHeader(string title, string iconGlyph, FluentTheme theme, FluentFonts fonts)
    {
        this.theme = theme;
        this.fonts = fonts;
        this.iconGlyph = iconGlyph;

        SetStyle(ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.ResizeRedraw |
                 ControlStyles.UserPaint, true);
        DoubleBuffered = false;

        BackColor = theme.WindowBackground;
        titleLabel = new Label
        {
            Text = title,
            Font = fonts.SectionTitle,
            ForeColor = theme.TextPrimary,
            BackColor = theme.WindowBackground,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            UseMnemonic = false,
            Margin = Padding.Empty
        };
        Controls.Add(titleLabel);
        LayoutLabel();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        LayoutLabel();
    }

    private void LayoutLabel()
    {
        var iconArea = fonts.SectionIcon is not null && !string.IsNullOrEmpty(iconGlyph)
            ? LogicalToDeviceUnits(22)
            : 0;
        titleLabel.Bounds = new Rectangle(iconArea, 0, Math.Max(0, Width - iconArea), Height);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (fonts.SectionIcon is null || string.IsNullOrEmpty(iconGlyph))
            return;

        var rect = new Rectangle(0, 0, LogicalToDeviceUnits(20), Height);
        TextRenderer.DrawText(
            e.Graphics,
            iconGlyph,
            fonts.SectionIcon,
            rect,
            theme.TextSecondary,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPadding);
    }
}

internal sealed class FluentStatusBanner : Panel
{
    private FluentTheme theme;
    private FluentFonts fonts;
    private bool isWarning;
    private string currentText = "";
    private int lastAvailableWidth = -1;

    public Label MessageLabel { get; }

    public FluentTheme Theme
    {
        get => theme;
        set
        {
            theme = value;
            ApplyPalette();
            Invalidate();
        }
    }

    public FluentFonts Fonts
    {
        get => fonts;
        set
        {
            fonts = value;
            MessageLabel.Font = fonts.Status;
            if (lastAvailableWidth > 0)
                UpdateStatus(currentText, isWarning, lastAvailableWidth, force: true);
        }
    }

    public FluentStatusBanner(FluentTheme theme, FluentFonts fonts)
    {
        this.theme = theme;
        this.fonts = fonts;

        SetStyle(ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.ResizeRedraw |
                 ControlStyles.UserPaint, true);
        DoubleBuffered = false;

        MessageLabel = new Label
        {
            Font = fonts.Status,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = false,
            UseMnemonic = false,
            Margin = Padding.Empty
        };
        Controls.Add(MessageLabel);
        ApplyPalette();
    }

    public bool UpdateStatus(string text, bool warning, int availableWidth, bool force = false)
    {
        var changed = force || !string.Equals(currentText, text, StringComparison.Ordinal) ||
                      isWarning != warning || lastAvailableWidth != availableWidth;
        if (!changed)
            return false;

        currentText = text;
        isWarning = warning;
        lastAvailableWidth = availableWidth;

        MessageLabel.Text = text;
        ApplyPalette();

        var padX = isWarning ? LogicalToDeviceUnits(10) : LogicalToDeviceUnits(2);
        var padY = isWarning ? LogicalToDeviceUnits(8) : LogicalToDeviceUnits(2);
        var iconSpace = isWarning && fonts.SmallIcon is not null ? LogicalToDeviceUnits(22) : 0;
        var textWidth = Math.Max(40, availableWidth - padX * 2 - iconSpace);

        var measured = TextRenderer.MeasureText(
            string.IsNullOrEmpty(text) ? " " : text,
            MessageLabel.Font,
            new Size(textWidth, int.MaxValue),
            TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPadding);

        var minHeight = isWarning ? LogicalToDeviceUnits(32) : LogicalToDeviceUnits(18);
        var newHeight = Math.Max(minHeight, measured.Height + padY * 2);

        var oldHeight = Height;
        Width = availableWidth;
        Height = newHeight;
        MessageLabel.Bounds = new Rectangle(padX + iconSpace, padY, textWidth, newHeight - padY * 2);
        Invalidate();
        return oldHeight != newHeight;
    }

    private void ApplyPalette()
    {
        BackColor = theme.WindowBackground;
        MessageLabel.BackColor = isWarning ? theme.InfoBarWarningBg : theme.WindowBackground;
        MessageLabel.ForeColor = isWarning ? theme.TextPrimary : theme.TextTertiary;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        e.Graphics.Clear(theme.WindowBackground);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (!isWarning || Width <= 2 || Height <= 2)
            return;

        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        var radius = LogicalToDeviceUnits(6);
        var bounds = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using var path = FluentDrawing.CreateRoundedRect(bounds, radius);
        using (var bgBrush = new SolidBrush(theme.InfoBarWarningBg))
            g.FillPath(bgBrush, path);
        using (var borderPen = new Pen(theme.InfoBarWarningBorder, 1f))
            g.DrawPath(borderPen, path);

        if (fonts.SmallIcon is not null)
        {
            var iconRect = new Rectangle(
                LogicalToDeviceUnits(10),
                LogicalToDeviceUnits(7),
                LogicalToDeviceUnits(18),
                LogicalToDeviceUnits(18));
            TextRenderer.DrawText(
                g,
                "\uE7BA",
                fonts.SmallIcon,
                iconRect,
                theme.InfoBarWarningIcon,
                TextFormatFlags.Top | TextFormatFlags.Left | TextFormatFlags.NoPadding);
        }
    }
}

internal sealed class FluentButton : Button
{
    private FluentTheme theme;
    private FluentFonts fonts;
    private bool isHovered;
    private bool isPressed;

    public FluentTheme Theme
    {
        get => theme;
        set
        {
            theme = value;
            Invalidate();
        }
    }

    public FluentFonts Fonts
    {
        get => fonts;
        set
        {
            fonts = value;
            Font = fonts.Button;
            Invalidate();
        }
    }

    public string IconGlyph { get; set; } = "\uE72C";

    public FluentButton(FluentTheme theme, FluentFonts fonts)
    {
        this.theme = theme;
        this.fonts = fonts;

        SetStyle(ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.ResizeRedraw |
                 ControlStyles.UserPaint, true);
        DoubleBuffered = false;

        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Font = fonts.Button;
        Cursor = Cursors.Hand;
        UseVisualStyleBackColor = false;
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        isHovered = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        isHovered = false;
        isPressed = false;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs mevent)
    {
        base.OnMouseDown(mevent);
        if (mevent.Button == MouseButtons.Left)
        {
            isPressed = true;
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs mevent)
    {
        base.OnMouseUp(mevent);
        isPressed = false;
        Invalidate();
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Cursor = Enabled ? Cursors.Hand : Cursors.Default;
        Invalidate();
    }

    protected override void OnPaintBackground(PaintEventArgs pevent)
    {
    }

    protected override void OnPaint(PaintEventArgs pevent)
    {
        if (Width <= 2 || Height <= 2)
            return;

        using var buffer = BufferedGraphicsManager.Current.Allocate(pevent.Graphics, ClientRectangle);
        var g = buffer.Graphics;
        g.Clear(Parent?.BackColor ?? theme.FooterBackground);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        var fill = !Enabled
            ? theme.DisabledFill
            : isPressed
                ? theme.AccentPressed
                : isHovered
                    ? theme.AccentHover
                    : theme.AccentFill;

        var textColor = Enabled ? theme.AccentButtonText : theme.DisabledText;

        var radius = LogicalToDeviceUnits(6);
        var bounds = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using (var path = FluentDrawing.CreateRoundedRect(bounds, radius))
        using (var brush = new SolidBrush(fill))
        {
            g.FillPath(brush, path);

            if (Enabled)
            {
                var borderColor = Color.FromArgb(40, 255, 255, 255);
                using var borderPen = new Pen(borderColor, 1f);
                g.DrawPath(borderPen, path);
            }
        }

        if (Focused && ShowFocusCues)
        {
            var focusRect = Rectangle.Inflate(ClientRectangle, -3, -3);
            ControlPaint.DrawFocusRectangle(g, focusRect, textColor, fill);
        }

        var hasIcon = fonts.SmallIcon is not null && !string.IsNullOrEmpty(IconGlyph);
        var textSize = TextRenderer.MeasureText(g, Text, Font, new Size(Width, Height), TextFormatFlags.NoPadding);
        var gap = hasIcon ? LogicalToDeviceUnits(6) : 0;
        var iconWidth = hasIcon ? LogicalToDeviceUnits(14) : 0;
        var totalWidth = iconWidth + gap + textSize.Width;

        var startX = Math.Max(LogicalToDeviceUnits(8), (Width - totalWidth) / 2);

        if (hasIcon)
        {
            var iconRect = new Rectangle(startX, 0, iconWidth, Height);
            TextRenderer.DrawText(
                g,
                IconGlyph,
                fonts.SmallIcon,
                iconRect,
                textColor,
                TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
        }

        var textRect = new Rectangle(startX + iconWidth + gap, 0, Math.Max(0, Width - (startX + iconWidth + gap)), Height);
        TextRenderer.DrawText(
            g,
            Text,
            Font,
            textRect,
            textColor,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPadding);

        buffer.Render(pevent.Graphics);
    }
}
