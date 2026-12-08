using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace LimitMonitor;

internal enum TaskbarWidgetDock
{
    RightNearTray,
    LeftNearWeather
}

internal sealed class TaskbarWidgetForm : Form
{
    private const int WsExLayered = 0x00080000;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExNoActivate = 0x08000000;
    private const int WsExTopMost = 0x00000008;

    private const uint SwpNoActivate = 0x0010;
    private const uint SwpShowWindow = 0x0040;
    private static readonly IntPtr HwndTopMost = new(-1);

    private const int UlwAlpha = 0x00000002;
    private const byte AcSrcOver = 0x00;
    private const byte AcSrcAlpha = 0x01;

    private FluentTheme theme;
    private readonly FluentFonts fonts = new();
    private readonly System.Windows.Forms.Timer syncTimer = new() { Interval = 600 };
    private readonly ToolTip hints = new();

    private bool widgetEnabled = true;
    private TaskbarWidgetDock dockMode = TaskbarWidgetDock.RightNearTray;
    private bool isHovered;
    private bool isPressed;
    private bool isDisposed;

    private string line1Text = "Лимиты —";
    private string line2Text = "Проверка сети…";
    private int? gaugePercent;
    private Color gaugeColor;
    private bool routeWarning;
    private string lastRenderedSignature = "";
    private Rectangle lastPlacedBounds;

    public event EventHandler? PanelToggleRequested;
    public event EventHandler<Point>? ContextMenuRequested;

    public bool WidgetEnabled
    {
        get => widgetEnabled;
        set
        {
            if (widgetEnabled == value)
                return;

            widgetEnabled = value;
            if (!widgetEnabled)
                Hide();
            else
                SyncWithTaskbar();
        }
    }

    public TaskbarWidgetDock DockMode
    {
        get => dockMode;
        set
        {
            if (dockMode == value)
                return;

            dockMode = value;
            lastPlacedBounds = Rectangle.Empty;
            SyncWithTaskbar();
        }
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= WsExLayered | WsExToolWindow | WsExNoActivate | WsExTopMost;
            return cp;
        }
    }

    public TaskbarWidgetForm()
    {
        theme = FluentTheme.FromWindowsTaskbar();
        gaugeColor = theme.TextTertiary;

        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        Size = new Size(164, 40);
        Cursor = Cursors.Hand;

        syncTimer.Tick += (_, _) => SyncWithTaskbar();
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
    }

    public void Start()
    {
        syncTimer.Start();
        SyncWithTaskbar();
    }

    public Point GetAnchorPoint() => new(Left + Width / 2, Top);

    public void UpdateState(
        Reading<IReadOnlyList<LimitWindow>>? codexLimits,
        string? codexError,
        bool checkingCodex,
        Reading<IReadOnlyList<AntigravityWindow>>? agyLimits,
        string? agyError,
        bool checkingAgy,
        Reading<ExitCountry>? chatGpt,
        string? chatGptError,
        Reading<ExitCountry>? antigravity,
        string? antigravityError,
        bool checkingRoutes,
        bool routesEnabled,
        string? limitsPause)
    {
        var now = DateTimeOffset.UtcNow;

        var codexMin = GetMinActiveRemaining(codexLimits?.Value.Select(w => (w.Remaining, w.ResetsAt)), now);
        var agyMin = GetMinActiveRemaining(agyLimits?.Value.Select(w => (w.Remaining, w.ResetsAt)), now);

        string newLine1;
        if (limitsPause is not null)
            newLine1 = "Лимиты на паузе";
        else if (codexMin is { } c && agyMin is { } a)
            newLine1 = $"CDX {c}% · AGY {a}%";
        else if (codexMin is { } cOnly)
            newLine1 = $"Codex {cOnly}%";
        else if (agyMin is { } aOnly)
            newLine1 = $"AGY {aOnly}%";
        else if (checkingCodex || checkingAgy)
            newLine1 = "Обновление…";
        else
            newLine1 = "Лимиты —";

        int? newGaugePct = (codexMin, agyMin) switch
        {
            ({ } cVal, { } aVal) => Math.Min(cVal, aVal),
            ({ } cVal, null) => cVal,
            (null, { } aVal) => aVal,
            _ => null
        };

        var newGaugeColor = newGaugePct is null
            ? theme.TextTertiary
            : newGaugePct <= 10
                ? theme.StatusCritical
                : newGaugePct <= 35
                    ? theme.StatusWarning
                    : theme.StatusGood;

        string newLine2;
        var newRouteWarn = false;
        if (limitsPause == Egress.RussianIpPause)
        {
            newLine2 = "IP RU";
            newRouteWarn = true;
        }
        else if (!routesEnabled)
        {
            newLine2 = "Страна скрыта";
        }
        else
        {
            var gptCode = chatGpt?.Value.Code;
            var agyCode = antigravity?.Value.Code;
            var hasError = chatGptError is not null || antigravityError is not null;

            if (gptCode is not null && agyCode is not null)
            {
                newLine2 = string.Equals(gptCode, agyCode, StringComparison.Ordinal)
                    ? (hasError ? $"{gptCode} · Сбой" : $"{gptCode} · Сеть ОК")
                    : $"GPT {gptCode} · AGY {agyCode}";
                newRouteWarn = hasError;
            }
            else if (gptCode is not null)
            {
                newLine2 = $"GPT {gptCode}";
                newRouteWarn = antigravityError is not null;
            }
            else if (agyCode is not null)
            {
                newLine2 = $"AGY {agyCode}";
                newRouteWarn = chatGptError is not null;
            }
            else if (checkingRoutes)
            {
                newLine2 = "Проверка сети…";
            }
            else if (hasError)
            {
                newLine2 = "Ошибка сети";
                newRouteWarn = true;
            }
            else
            {
                newLine2 = "Ожидание…";
            }
        }

        line1Text = newLine1;
        line2Text = newLine2;
        gaugePercent = newGaugePct;
        gaugeColor = newGaugeColor;
        routeWarning = newRouteWarn;

        var tip = limitsPause ?? ($"Codex: {(codexMin is { } cv ? $"{cv}%" : codexError ?? "нет данных")}\n" +
                  $"Antigravity: {(agyMin is { } av ? $"{av}%" : agyError ?? "нет данных")}\n" +
                  $"Выход: {newLine2}");
        if (!string.Equals(hints.GetToolTip(this), tip, StringComparison.Ordinal))
            hints.SetToolTip(this, tip);

        if (Visible && IsHandleCreated)
            RefreshVisual();
    }

    private static int? GetMinActiveRemaining(IEnumerable<(int Remaining, DateTimeOffset? ResetsAt)>? items, DateTimeOffset now)
    {
        if (items is null)
            return null;

        int? min = null;
        foreach (var (remaining, resetsAt) in items)
        {
            if (resetsAt is { } r && r <= now)
                continue;

            min = min is { } current ? Math.Min(current, remaining) : remaining;
        }

        return min;
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        if (!isHovered)
        {
            isHovered = true;
            RefreshVisual(force: true);
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (isHovered || isPressed)
        {
            isHovered = false;
            isPressed = false;
            RefreshVisual(force: true);
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left)
        {
            isPressed = true;
            RefreshVisual(force: true);
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (isPressed)
        {
            isPressed = false;
            RefreshVisual(force: true);
        }
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button == MouseButtons.Left)
            PanelToggleRequested?.Invoke(this, EventArgs.Empty);
        else if (e.Button == MouseButtons.Right)
            ContextMenuRequested?.Invoke(this, Cursor.Position);
    }

    private void SyncWithTaskbar()
    {
        if (isDisposed || !widgetEnabled)
            return;

        var tray = FindWindow("Shell_TrayWnd", null);
        if (tray == IntPtr.Zero || !IsWindowVisible(tray) || !GetWindowRect(tray, out var trayRect))
        {
            if (Visible)
                Hide();
            return;
        }

        var trayWidth = trayRect.Right - trayRect.Left;
        var trayHeight = trayRect.Bottom - trayRect.Top;
        if (trayWidth <= 0 || trayHeight <= 0 || IsFullscreenActive(trayRect))
        {
            if (Visible)
                Hide();
            return;
        }

        var targetSize = MeasureWidgetSize(trayHeight);
        var targetY = trayRect.Top + (trayHeight - targetSize.Height) / 2;
        var targetX = ComputeTargetX(tray, trayRect, targetSize.Width);
        var targetBounds = new Rectangle(targetX, targetY, targetSize.Width, targetSize.Height);

        if (Bounds != targetBounds)
            Bounds = targetBounds;

        if (!Visible)
            Show();

        RefreshVisual();

        if (lastPlacedBounds != targetBounds)
        {
            lastPlacedBounds = targetBounds;
            SetWindowPos(Handle, HwndTopMost, targetX, targetY, targetSize.Width, targetSize.Height, SwpNoActivate | SwpShowWindow);
        }
        else
        {
            SetWindowPos(Handle, HwndTopMost, targetX, targetY, targetSize.Width, targetSize.Height, SwpNoActivate);
        }
    }

    private int ComputeTargetX(IntPtr tray, RECT trayRect, int widgetWidth)
    {
        var minX = trayRect.Left + Scale(8);
        var maxX = Math.Max(minX, trayRect.Right - widgetWidth - Scale(8));

        if (dockMode == TaskbarWidgetDock.LeftNearWeather)
        {
            var weatherEnabled = IsWeatherWidgetEnabled();
            var leftOffset = weatherEnabled ? Scale(168) : Scale(12);
            return Math.Clamp(trayRect.Left + leftOffset, minX, maxX);
        }

        var notify = FindWindowEx(tray, IntPtr.Zero, "TrayNotifyWnd", null);
        if (notify != IntPtr.Zero && GetWindowRect(notify, out var notifyRect) &&
            notifyRect.Left > trayRect.Left + widgetWidth + Scale(16))
        {
            return Math.Clamp(notifyRect.Left - widgetWidth - Scale(8), minX, maxX);
        }

        return Math.Clamp(trayRect.Right - widgetWidth - Scale(260), minX, maxX);
    }

    private static bool IsWeatherWidgetEnabled()
    {
        try
        {
            var val = Registry.GetValue(
                @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced",
                "TaskbarDa",
                1);
            return val is not int intVal || intVal != 0;
        }
        catch
        {
            return true;
        }
    }

    private bool IsFullscreenActive(RECT trayRect)
    {
        if (SHQueryUserNotificationState(out var state) == 0 && state is 2 or 3)
            return true;

        var fg = GetForegroundWindow();
        if (fg == IntPtr.Zero || fg == Handle)
            return false;

        GetWindowThreadProcessId(fg, out var fgPid);
        if (fgPid == (uint)Environment.ProcessId)
            return false;

        var cls = new System.Text.StringBuilder(64);
        _ = GetClassName(fg, cls, cls.Capacity);
        var className = cls.ToString();
        if (className is "Shell_TrayWnd" or "Progman" or "WorkerW" or "NotifyIconOverflowWindow")
            return false;

        if (!GetWindowRect(fg, out var fgRect))
            return false;

        var screen = Screen.FromRectangle(new Rectangle(trayRect.Left, trayRect.Top,
            Math.Max(1, trayRect.Right - trayRect.Left), Math.Max(1, trayRect.Bottom - trayRect.Top))).Bounds;

        return fgRect.Left <= screen.Left && fgRect.Top <= screen.Top &&
               fgRect.Right >= screen.Right && fgRect.Bottom >= screen.Bottom;
    }

    private Size MeasureWidgetSize(int trayHeight)
    {
        var h = Math.Clamp(trayHeight - Scale(8), Scale(34), Scale(42));
        var padX = Scale(10);
        var iconSize = Scale(20);
        var iconGap = Scale(8);

        using var tmp = new Bitmap(1, 1, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(tmp);
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        using var fmt = StringFormat.GenericTypographic;

        var w1 = g.MeasureString(line1Text, fonts.WidgetPrimary, 400, fmt).Width;
        var w2 = g.MeasureString(line2Text, fonts.WidgetSecondary, 400, fmt).Width;
        var textW = (int)Math.Ceiling(Math.Max(w1, w2));

        var w = Math.Clamp(padX * 2 + iconSize + iconGap + textW + Scale(2), Scale(124), Scale(220));
        return new Size(w, h);
    }

    private void RefreshVisual(bool force = false)
    {
        if (!IsHandleCreated || Width <= 2 || Height <= 2)
            return;

        var sig = $"{Width}x{Height}|{theme.IsDark}|{isHovered}|{isPressed}|{line1Text}|{line2Text}|{gaugePercent}|{gaugeColor.ToArgb()}|{routeWarning}";
        if (!force && string.Equals(lastRenderedSignature, sig, StringComparison.Ordinal))
            return;

        lastRenderedSignature = sig;
        using var bmp = RenderWidgetBitmap(Width, Height);
        PushLayeredBitmap(bmp);
    }

    internal Bitmap RenderWidgetBitmap(int width, int height)
    {
        var bmp = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.Clear(Color.Transparent);

        var pillBounds = new RectangleF(0.5f, 0.5f, width - 1.5f, height - 1.5f);
        var radius = Scale(4);
        using var pillPath = FluentDrawing.CreateRoundedRect(pillBounds, radius);

        Color fill;
        Color? border = null;
        if (isPressed)
        {
            fill = theme.IsDark ? Color.FromArgb(14, 255, 255, 255) : Color.FromArgb(10, 0, 0, 0);
            border = theme.IsDark ? Color.FromArgb(20, 255, 255, 255) : Color.FromArgb(16, 0, 0, 0);
        }
        else if (isHovered)
        {
            fill = theme.IsDark ? Color.FromArgb(22, 255, 255, 255) : Color.FromArgb(16, 0, 0, 0);
            border = theme.IsDark ? Color.FromArgb(30, 255, 255, 255) : Color.FromArgb(22, 0, 0, 0);
        }
        else
        {
            // Alpha = 1 keeps the full rectangle hit-testable on layered windows while remaining visually transparent.
            fill = Color.FromArgb(1, 0, 0, 0);
        }

        using (var bgBrush = new SolidBrush(fill))
            g.FillPath(bgBrush, pillPath);

        if (border is { } bColor)
        {
            using var borderPen = new Pen(bColor, 1f);
            g.DrawPath(borderPen, pillPath);
        }

        var padX = Scale(10);
        var iconSize = Scale(20);
        var iconGap = Scale(8);
        var iconY = (height - iconSize) / 2f;
        var iconRect = new RectangleF(padX, iconY, iconSize, iconSize);

        var stroke = Math.Max(2f, Scale(23) / 10f);
        var ringRect = RectangleF.Inflate(iconRect, -stroke / 2f, -stroke / 2f);
        var trackColor = theme.IsDark ? Color.FromArgb(55, 255, 255, 255) : Color.FromArgb(45, 0, 0, 0);
        using (var trackPen = new Pen(trackColor, stroke))
            g.DrawEllipse(trackPen, ringRect);

        if (gaugePercent is > 0)
        {
            var sweep = 360f * (Math.Clamp(gaugePercent.Value, 0, 100) / 100f);
            using var arcPen = new Pen(gaugeColor, stroke)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round
            };
            g.DrawArc(arcPen, ringRect, -90f, sweep);
        }

        var dotSize = Math.Max(4f, iconSize * 0.28f);
        var dotRect = new RectangleF(
            iconRect.Left + (iconRect.Width - dotSize) / 2f,
            iconRect.Top + (iconRect.Height - dotSize) / 2f,
            dotSize,
            dotSize);
        using (var dotBrush = new SolidBrush(gaugeColor))
            g.FillEllipse(dotBrush, dotRect);

        var textX = padX + iconSize + iconGap;
        var textWidth = Math.Max(10, width - textX - padX + Scale(2));
        var primaryColor = theme.IsDark ? Color.FromArgb(245, 255, 255, 255) : Color.FromArgb(245, 26, 26, 26);
        var secondaryColor = routeWarning
            ? theme.StatusWarning
            : theme.IsDark
                ? Color.FromArgb(215, 200, 200, 200)
                : Color.FromArgb(215, 92, 92, 92);

        using var fmt = new StringFormat(StringFormat.GenericTypographic)
        {
            Trimming = StringTrimming.EllipsisCharacter,
            FormatFlags = StringFormatFlags.NoWrap
        };

        var line1Height = fonts.WidgetPrimary.GetHeight(g);
        var line2Height = fonts.WidgetSecondary.GetHeight(g);
        var lineGap = Scale(1);
        var totalTextHeight = line1Height + lineGap + line2Height;
        var startY = (height - totalTextHeight) / 2f;

        using (var b1 = new SolidBrush(primaryColor))
            g.DrawString(line1Text, fonts.WidgetPrimary, b1, new RectangleF(textX, startY, textWidth, line1Height + 2), fmt);

        using (var b2 = new SolidBrush(secondaryColor))
            g.DrawString(line2Text, fonts.WidgetSecondary, b2, new RectangleF(textX, startY + line1Height + lineGap, textWidth, line2Height + 2), fmt);

        return bmp;
    }

    private void PushLayeredBitmap(Bitmap bitmap)
    {
        var screenDc = GetDC(IntPtr.Zero);
        var memDc = CreateCompatibleDC(screenDc);
        var hBitmap = IntPtr.Zero;
        var oldBitmap = IntPtr.Zero;

        try
        {
            hBitmap = bitmap.GetHbitmap(Color.FromArgb(0));
            oldBitmap = SelectObject(memDc, hBitmap);

            var size = new SIZE(bitmap.Width, bitmap.Height);
            var pointSource = new POINT(0, 0);
            var topPos = new POINT(Left, Top);
            var blend = new BLENDFUNCTION
            {
                BlendOp = AcSrcOver,
                BlendFlags = 0,
                SourceConstantAlpha = 255,
                AlphaFormat = AcSrcAlpha
            };

            _ = UpdateLayeredWindow(Handle, screenDc, ref topPos, ref size, memDc, ref pointSource, 0, ref blend, UlwAlpha);
        }
        finally
        {
            if (oldBitmap != IntPtr.Zero)
                _ = SelectObject(memDc, oldBitmap);
            if (hBitmap != IntPtr.Zero)
                _ = DeleteObject(hBitmap);
            _ = DeleteDC(memDc);
            _ = ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (isDisposed || !IsHandleCreated)
            return;

        if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color)
        {
            BeginInvoke(() =>
            {
                if (isDisposed)
                    return;

                theme = FluentTheme.FromWindowsTaskbar();
                lastRenderedSignature = "";
                RefreshVisual(force: true);
            });
        }
    }

    private int Scale(int logicalPx) => LogicalToDeviceUnits(logicalPx);

    protected override void Dispose(bool disposing)
    {
        if (disposing && !isDisposed)
        {
            isDisposed = true;
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
            syncTimer.Stop();
            syncTimer.Dispose();
            hints.Dispose();
            fonts.Dispose();
        }

        base.Dispose(disposing);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string? className, string? windowName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr childAfter, string? className, string? windowName);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder className, int maxCount);

    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out int pquns);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr hdc, IntPtr hgdiobj);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UpdateLayeredWindow(
        IntPtr hwnd,
        IntPtr hdcDst,
        ref POINT pptDst,
        ref SIZE psize,
        IntPtr hdcSrc,
        ref POINT pptSrc,
        int crKey,
        ref BLENDFUNCTION pblend,
        int dwFlags);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X, Y;
        public POINT(int x, int y) { X = x; Y = y; }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SIZE
    {
        public int Width, Height;
        public SIZE(int width, int height) { Width = width; Height = height; }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct BLENDFUNCTION
    {
        public byte BlendOp;
        public byte BlendFlags;
        public byte SourceConstantAlpha;
        public byte AlphaFormat;
    }
}
