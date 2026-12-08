using System.Globalization;
using Microsoft.Win32;

namespace LimitMonitor;

internal sealed class MonitorForm : Form
{
    private FluentTheme theme;
    private readonly FluentFonts fonts = new();
    private readonly Panel scroll;
    private readonly Panel content;
    private readonly Panel footer;
    private readonly Label autoRefreshLabel;
    private readonly FluentButton refresh;
    private readonly ToolTip hints = new();

    private readonly FluentSectionHeader codexHeader;
    private readonly QuotaCard[] codexCards;
    private readonly FluentStatusBanner limitStatusBanner;

    private readonly FluentSectionHeader antigravityHeader;
    private readonly List<QuotaCard> antigravityCards = [];
    private readonly FluentStatusBanner antigravityStatusBanner;

    private readonly FluentSectionHeader routeHeader;
    private readonly RouteCard[] routeCards;

    private string limitStatusText = "";
    private bool limitStatusWarning;
    private string antigravityStatusText = "";
    private bool antigravityStatusWarning;
    private Point? lastAnchor;
    private bool reflowing;
    private bool isDisposed;

    public event EventHandler? RefreshRequested;

    public MonitorForm()
    {
        theme = FluentTheme.FromWindows();

        Text = "Монитор лимитов и сети";
        ShowIcon = false;
        ClientSize = new Size(436, 460);
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        DoubleBuffered = true;
        Font = fonts.CompactCardDetail;
        BackColor = theme.WindowBackground;
        ForeColor = theme.TextPrimary;

        footer = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = LogicalToDeviceUnits(46),
            BackColor = theme.FooterBackground
        };
        footer.Paint += OnFooterPaint;
        footer.SizeChanged += (_, _) => LayoutFooter();

        autoRefreshLabel = new Label
        {
            Text = "Автообновление · 5 мин",
            Font = fonts.Status,
            ForeColor = theme.TextTertiary,
            BackColor = theme.FooterBackground,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            UseMnemonic = false
        };

        refresh = new FluentButton(theme, fonts)
        {
            Text = "Обновить",
            IconGlyph = "\uE72C",
            Size = new Size(LogicalToDeviceUnits(114), LogicalToDeviceUnits(30))
        };
        refresh.Click += (_, _) => RefreshRequested?.Invoke(this, EventArgs.Empty);

        footer.Controls.Add(autoRefreshLabel);
        footer.Controls.Add(refresh);

        scroll = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            BackColor = theme.WindowBackground
        };
        scroll.SizeChanged += (_, _) => ReflowLayout();

        content = new Panel
        {
            Location = Point.Empty,
            BackColor = theme.WindowBackground
        };
        scroll.Controls.Add(content);

        codexHeader = new FluentSectionHeader("Лимиты Codex", "\uE756", theme, fonts);
        codexCards = [CreateQuotaCard(), CreateQuotaCard()];
        limitStatusBanner = new FluentStatusBanner(theme, fonts);

        antigravityHeader = new FluentSectionHeader("Лимиты Antigravity", "\uE945", theme, fonts);
        antigravityStatusBanner = new FluentStatusBanner(theme, fonts);

        routeHeader = new FluentSectionHeader("Страна выхода", "\uE774", theme, fonts);
        routeCards = [CreateRouteCard("ChatGPT"), CreateRouteCard("Antigravity")];

        content.Controls.Add(codexHeader);
        content.Controls.Add(codexCards[0].Card);
        content.Controls.Add(codexCards[1].Card);
        content.Controls.Add(limitStatusBanner);
        content.Controls.Add(antigravityHeader);
        content.Controls.Add(antigravityStatusBanner);
        content.Controls.Add(routeHeader);
        content.Controls.Add(routeCards[0].Card);
        content.Controls.Add(routeCards[1].Card);

        Controls.Add(scroll);
        Controls.Add(footer);
        AcceptButton = refresh;

        FormClosing += (_, e) =>
        {
            if (e.CloseReason != CloseReason.UserClosing)
                return;

            e.Cancel = true;
            Hide();
        };

        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

        SetLimits(null, null, checking: false);
        SetAntigravityLimits(null, null, checking: false);
        SetRoute(0, null, null, checking: false, enabled: true);
        SetRoute(1, null, null, checking: false, enabled: true);

        LayoutFooter();
        ReflowLayout();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Win11Dwm.ApplyToWindow(Handle, theme);
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        footer.Height = LogicalToDeviceUnits(46);
        refresh.Size = new Size(LogicalToDeviceUnits(114), LogicalToDeviceUnits(30));
        LayoutFooter();
        ReflowLayout();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            Hide();
            return true;
        }

        if (keyData == Keys.F5 && refresh.Enabled)
        {
            RefreshRequested?.Invoke(this, EventArgs.Empty);
            return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    public void Open() => Open(null);

    public void Open(Point? anchorScreenPoint)
    {
        lastAnchor = anchorScreenPoint;
        if (!Visible)
        {
            ReflowLayout();
            var screen = anchorScreenPoint is { } pt
                ? Screen.FromPoint(pt)
                : Screen.FromPoint(Cursor.Position);
            FitToScreen(screen, anchorScreenPoint);
            Show();
            FitToScreen(Screen.FromControl(this), anchorScreenPoint);
        }
        else if (anchorScreenPoint is not null)
        {
            FitToScreen(Screen.FromPoint(anchorScreenPoint.Value), anchorScreenPoint);
        }

        Activate();
    }

    public void Toggle(Point? anchorScreenPoint = null)
    {
        if (Visible)
        {
            Hide();
            return;
        }

        Open(anchorScreenPoint);
    }

    public void SetRefreshing(bool refreshing)
    {
        var text = refreshing ? "Обновление…" : "Обновить";
        var enabled = !refreshing;
        if (refresh.Enabled == enabled && string.Equals(refresh.Text, text, StringComparison.Ordinal))
            return;

        refresh.Enabled = enabled;
        refresh.Text = text;
        refresh.Invalidate();
    }

    public void SetLimits(Reading<IReadOnlyList<LimitWindow>>? last, string? error, bool checking)
    {
        var now = DateTimeOffset.UtcNow;
        var layoutDirty = false;

        for (var index = 0; index < codexCards.Length; index++)
        {
            var window = last is not null && index < last.Value.Count ? last.Value[index] : null;
            var title = window is null
                ? (index == 0 ? "Основное окно" : "Дополнительное окно")
                : FormatDuration(window.DurationMinutes, index);

            if (UpdateQuotaCard(codexCards[index], title, window?.Remaining, window?.ResetsAt, notStarted: false, now))
                layoutDirty = true;
        }

        var statusText = FormatLimitStatus(last?.At, checking ? "Читаем лимиты Codex…" : error);
        var isWarning = !checking && error is not null;
        if (!string.Equals(limitStatusText, statusText, StringComparison.Ordinal) || limitStatusWarning != isWarning)
        {
            limitStatusText = statusText;
            limitStatusWarning = isWarning;
            layoutDirty = true;
        }

        if (layoutDirty)
            ReflowAndFitIfVisible();
    }

    public void SetAntigravityLimits(Reading<IReadOnlyList<AntigravityWindow>>? last, string? error, bool checking)
    {
        var windows = last?.Value ?? [];
        var countChanged = windows.Count != antigravityCards.Count;
        if (countChanged)
            ResizeAntigravityRows(windows.Count);

        var layoutDirty = countChanged;
        var now = DateTimeOffset.UtcNow;

        for (var index = 0; index < windows.Count; index++)
        {
            var window = windows[index];
            var card = antigravityCards[index];
            var title = $"{window.Group} · {window.Period}";
            if (!string.Equals(card.Title.Text, title, StringComparison.Ordinal))
                hints.SetToolTip(card.Title, title);

            if (UpdateQuotaCard(card, title, window.Remaining, window.ResetsAt, window.NotStarted, now))
                layoutDirty = true;
        }

        var statusText = FormatLimitStatus(last?.At, checking ? "Читаем лимиты Antigravity…" : error);
        var isWarning = !checking && error is not null;
        if (!string.Equals(antigravityStatusText, statusText, StringComparison.Ordinal) || antigravityStatusWarning != isWarning)
        {
            antigravityStatusText = statusText;
            antigravityStatusWarning = isWarning;
            layoutDirty = true;
        }

        if (layoutDirty)
            ReflowAndFitIfVisible();
    }

    public void SetRoute(int index, Reading<ExitCountry>? last, string? error, bool checking, bool enabled)
    {
        var card = routeCards[index];
        var country = enabled ? last?.Value : null;
        var countryText = country is null ? "—" : $"{country.DisplayName} ({country.Code})";
        var routeStatusColor = country?.Code == "RU" ? theme.StatusWarning : theme.StatusGood;
        var countryColor = country is not null && error is null ? routeStatusColor : theme.TextTertiary;

        var dotColor = !enabled
            ? theme.TextTertiary
            : error is not null
                ? theme.StatusWarning
                : country is not null
                    ? routeStatusColor
                    : theme.TextTertiary;

        var status = checking ? "Проверяем…" : error;
        var method = country?.Method switch
        {
            RouteMethod.ChatGpt => "Ответ chatgpt.com",
            RouteMethod.AntigravityProxy => "Оценка через прокси для antigravity.google",
            RouteMethod.AntigravityDirect => "Оценка по запросу без HTTP-прокси",
            _ => null
        };
        if (method is not null && last is not null)
            method += $" · {last.At.ToLocalTime():HH:mm}";

        var detailText = enabled
            ? (status is not null && method is not null ? $"{method}\n{status}" : status ?? method ?? "Ожидаем проверку")
            : "Страна выхода скрыта";

        var changed = false;
        if (!string.Equals(card.Country.Text, countryText, StringComparison.Ordinal))
        {
            card.Country.Text = countryText;
            changed = true;
        }

        if (card.Country.ForeColor != countryColor)
            card.Country.ForeColor = countryColor;

        if (card.Dot.DotColor != dotColor)
            card.Dot.DotColor = dotColor;

        if (!string.Equals(card.Detail.Text, detailText, StringComparison.Ordinal))
        {
            card.Detail.Text = detailText;
            changed = true;
        }

        var hint = index == 0
            ? "Страна, которую ChatGPT видит при запросе из монитора."
            : "Контрольный запрос Cloudflare использует прокси, выбранный для antigravity.google. " +
              "При раздельной маршрутизации VPN или прокси путь может отличаться от маршрута Antigravity.";
        if (!string.Equals(hints.GetToolTip(card.Detail), hint, StringComparison.Ordinal))
            hints.SetToolTip(card.Detail, hint);

        if (changed)
            ReflowAndFitIfVisible();
    }

    internal static string FormatDuration(int? minutes, int index) => minutes switch
    {
        null => index == 0 ? "Основное окно" : "Дополнительное окно",
        int n when n % 1440 == 0 => $"{n / 1440} дн.",
        int n when n % 60 == 0 => $"{n / 60} ч",
        int n => $"{n} мин"
    };

    private static string FormatLimitStatus(DateTimeOffset? updatedAt, string? detail)
    {
        if (updatedAt is { } timestamp)
        {
            var time = timestamp.ToLocalTime().ToString("HH:mm");
            detail = detail is null ? $"Обновлено в {time}" : $"{detail}\nПоследние данные в {time}";
        }

        return detail ?? "Ожидаем первое обновление";
    }

    private static string FormatReset(DateTimeOffset? reset, DateTimeOffset now)
    {
        if (reset is null)
            return "Время сброса неизвестно";

        var left = reset.Value - now;
        if (left <= TimeSpan.Zero)
            return "Ожидаем данные после сброса";
        if (left.TotalMinutes < 1)
            return "Сброс через < 1 мин";
        if (left.TotalDays >= 1)
            return $"Сброс через {left.Days} дн. {left.Hours} ч";
        if (left.TotalHours >= 1)
            return $"Сброс через {left.Hours} ч {left.Minutes} мин";

        return $"Сброс через {left.Minutes} мин";
    }

    private bool UpdateQuotaCard(
        QuotaCard card,
        string title,
        int? remaining,
        DateTimeOffset? resetsAt,
        bool notStarted,
        DateTimeOffset now)
    {
        var expired = resetsAt <= now;
        var valueText = remaining is null || expired ? "—" : $"{remaining}% осталось";
        var resetText = remaining is null ? "Нет данных" : notStarted ? "Окно ещё не началось" : FormatReset(resetsAt, now);

        var semanticColor = remaining is null || expired
            ? theme.TextTertiary
            : remaining <= 10
                ? theme.StatusCritical
                : remaining <= 35
                    ? theme.StatusWarning
                    : theme.StatusGood;

        var barColor = remaining is null || expired ? theme.ProgressTrack : semanticColor;
        var barPct = remaining is null || expired ? (int?)null : remaining;

        var changed = false;
        if (!string.Equals(card.Title.Text, title, StringComparison.Ordinal))
        {
            card.Title.Text = title;
            changed = true;
        }

        if (!string.Equals(card.Value.Text, valueText, StringComparison.Ordinal))
        {
            card.Value.Text = valueText;
            changed = true;
        }

        if (card.Value.ForeColor != semanticColor)
            card.Value.ForeColor = semanticColor;

        if (card.Bar.FillColor != barColor)
            card.Bar.FillColor = barColor;

        if (card.Bar.Percentage != barPct)
            card.Bar.Percentage = barPct;

        if (!string.Equals(card.Reset.Text, resetText, StringComparison.Ordinal))
        {
            card.Reset.Text = resetText;
            changed = true;
        }

        var tooltip = resetsAt?.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);
        if (!string.Equals(hints.GetToolTip(card.Reset), tooltip, StringComparison.Ordinal))
            hints.SetToolTip(card.Reset, tooltip);

        return changed;
    }

    private void ResizeAntigravityRows(int count)
    {
        content.SuspendLayout();
        while (antigravityCards.Count > count)
        {
            var index = antigravityCards.Count - 1;
            var removed = antigravityCards[index];
            content.Controls.Remove(removed.Card);
            removed.Card.Dispose();
            antigravityCards.RemoveAt(index);
        }

        while (antigravityCards.Count < count)
        {
            var created = CreateQuotaCard();
            antigravityCards.Add(created);
            content.Controls.Add(created.Card);
        }

        content.ResumeLayout(performLayout: false);
    }

    private QuotaCard CreateQuotaCard()
    {
        var card = new FluentCard(theme);
        var title = MakeCardLabel(fonts.CompactCardTitle, theme.TextPrimary);
        var value = MakeCardLabel(fonts.CompactCardValue, theme.TextTertiary);
        var bar = new FluentProgressBar(theme);
        var reset = MakeCardLabel(fonts.CompactCardDetail, theme.TextSecondary, ellipsis: false);

        card.Controls.Add(title);
        card.Controls.Add(value);
        card.Controls.Add(bar);
        card.Controls.Add(reset);
        return new QuotaCard(card, title, value, bar, reset);
    }

    private RouteCard CreateRouteCard(string service)
    {
        var card = new FluentCard(theme);
        var dot = new FluentStatusDot(theme.TextTertiary);
        var title = MakeCardLabel(fonts.CompactCardTitle, theme.TextPrimary, text: service);
        var country = MakeCardLabel(fonts.CompactCardValue, theme.TextTertiary);
        var detail = MakeCardLabel(fonts.CompactCardDetail, theme.TextSecondary, ellipsis: false);

        card.Controls.Add(dot);
        card.Controls.Add(title);
        card.Controls.Add(country);
        card.Controls.Add(detail);
        return new RouteCard(card, dot, title, country, detail);
    }

    private static Label MakeCardLabel(
        Font font,
        Color color,
        ContentAlignment align = ContentAlignment.MiddleLeft,
        string text = "",
        bool ellipsis = true) =>
        new()
        {
            Text = text,
            Font = font,
            ForeColor = color,
            TextAlign = align,
            AutoEllipsis = ellipsis,
            UseMnemonic = false,
            Margin = Padding.Empty
        };

    private void ReflowAndFitIfVisible()
    {
        var oldHeight = content.Height;
        ReflowLayout();
        if (Visible && oldHeight != content.Height)
            FitToScreen(Screen.FromControl(this), lastAnchor);
    }

    private void ReflowLayout()
    {
        if (reflowing)
            return;

        reflowing = true;
        try
        {
            var containerWidth = scroll.ClientSize.Width;
            if (containerWidth <= 0)
                containerWidth = ClientSize.Width;

            var sidePad = LogicalToDeviceUnits(12);
            var topPad = LogicalToDeviceUnits(8);
            var bottomPad = LogicalToDeviceUnits(10);
            var headerHeight = LogicalToDeviceUnits(20);
            var headerGap = LogicalToDeviceUnits(5);
            var cardGap = LogicalToDeviceUnits(6);
            var statusGap = LogicalToDeviceUnits(4);
            var sectionGap = LogicalToDeviceUnits(10);
            var innerWidth = Math.Max(LogicalToDeviceUnits(200), containerWidth - sidePad * 2);

            content.SuspendLayout();
            var y = topPad;

            codexHeader.Bounds = new Rectangle(sidePad, y, innerWidth, headerHeight);
            y += headerHeight + headerGap;

            y = LayoutQuotaGrid(codexCards, sidePad, y, innerWidth, cardGap);
            y += statusGap;

            limitStatusBanner.UpdateStatus(limitStatusText, limitStatusWarning, innerWidth, force: true);
            limitStatusBanner.Location = new Point(sidePad, y);
            y += limitStatusBanner.Height + sectionGap;

            antigravityHeader.Bounds = new Rectangle(sidePad, y, innerWidth, headerHeight);
            y += headerHeight + headerGap;

            if (antigravityCards.Count > 0)
            {
                y = LayoutQuotaGrid(antigravityCards, sidePad, y, innerWidth, cardGap);
                y += statusGap;
            }

            antigravityStatusBanner.UpdateStatus(antigravityStatusText, antigravityStatusWarning, innerWidth, force: true);
            antigravityStatusBanner.Location = new Point(sidePad, y);
            y += antigravityStatusBanner.Height + sectionGap;

            routeHeader.Bounds = new Rectangle(sidePad, y, innerWidth, headerHeight);
            y += headerHeight + headerGap;

            y = LayoutRouteGrid(routeCards, sidePad, y, innerWidth, cardGap);
            y += bottomPad;

            content.Size = new Size(containerWidth, y);
            content.ResumeLayout(performLayout: true);
        }
        finally
        {
            reflowing = false;
        }
    }

    private int LayoutQuotaGrid(IReadOnlyList<QuotaCard> cards, int startX, int y, int innerWidth, int gap)
    {
        var colWidth = (innerWidth - gap) / 2;
        for (var i = 0; i < cards.Count; i += 2)
        {
            var hasPair = i + 1 < cards.Count;
            if (!hasPair)
            {
                var singleHeight = MeasureQuotaCardHeight(cards[i], innerWidth);
                ApplyQuotaCardLayout(cards[i], startX, y, innerWidth, singleHeight);
                y += singleHeight;
            }
            else
            {
                var leftHeight = MeasureQuotaCardHeight(cards[i], colWidth);
                var rightHeight = MeasureQuotaCardHeight(cards[i + 1], colWidth);
                var rowHeight = Math.Max(leftHeight, rightHeight);
                ApplyQuotaCardLayout(cards[i], startX, y, colWidth, rowHeight);
                ApplyQuotaCardLayout(cards[i + 1], startX + colWidth + gap, y, innerWidth - colWidth - gap, rowHeight);
                y += rowHeight;
            }

            if (i + 2 < cards.Count)
                y += gap;
        }

        return y;
    }

    private int MeasureQuotaCardHeight(QuotaCard item, int width)
    {
        var padX = LogicalToDeviceUnits(11);
        var padY = LogicalToDeviceUnits(8);
        var titleH = LogicalToDeviceUnits(17);
        var valueH = LogicalToDeviceUnits(18);
        var barH = LogicalToDeviceUnits(4);
        var gap1 = LogicalToDeviceUnits(1);
        var gap2 = LogicalToDeviceUnits(4);
        var gap3 = LogicalToDeviceUnits(4);
        var innerW = Math.Max(40, width - padX * 2);

        var resetMeasured = TextRenderer.MeasureText(
            string.IsNullOrEmpty(item.Reset.Text) ? " " : item.Reset.Text,
            item.Reset.Font,
            new Size(innerW, int.MaxValue),
            TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPadding);
        var resetH = Math.Max(LogicalToDeviceUnits(15), resetMeasured.Height);

        return padY + titleH + gap1 + valueH + gap2 + barH + gap3 + resetH + padY;
    }

    private void ApplyQuotaCardLayout(QuotaCard item, int x, int y, int width, int height)
    {
        var padX = LogicalToDeviceUnits(11);
        var padY = LogicalToDeviceUnits(8);
        var titleH = LogicalToDeviceUnits(17);
        var valueH = LogicalToDeviceUnits(18);
        var barH = LogicalToDeviceUnits(4);
        var gap1 = LogicalToDeviceUnits(1);
        var gap2 = LogicalToDeviceUnits(4);
        var gap3 = LogicalToDeviceUnits(4);
        var innerW = Math.Max(40, width - padX * 2);

        item.Title.Bounds = new Rectangle(padX, padY, innerW, titleH);
        var valueY = padY + titleH + gap1;
        item.Value.Bounds = new Rectangle(padX, valueY, innerW, valueH);

        var barY = valueY + valueH + gap2;
        item.Bar.Bounds = new Rectangle(padX, barY, innerW, barH);

        var resetY = barY + barH + gap3;
        var resetH = Math.Max(LogicalToDeviceUnits(15), height - resetY - padY);
        item.Reset.Bounds = new Rectangle(padX, resetY, innerW, resetH);

        item.Card.Bounds = new Rectangle(x, y, width, height);
    }

    private int LayoutRouteGrid(IReadOnlyList<RouteCard> cards, int startX, int y, int innerWidth, int gap)
    {
        var colWidth = (innerWidth - gap) / 2;
        var rightWidth = innerWidth - colWidth - gap;
        var h0 = MeasureRouteCardHeight(cards[0], colWidth);
        var h1 = MeasureRouteCardHeight(cards[1], rightWidth);
        var rowHeight = Math.Max(h0, h1);

        ApplyRouteCardLayout(cards[0], startX, y, colWidth, rowHeight);
        ApplyRouteCardLayout(cards[1], startX + colWidth + gap, y, rightWidth, rowHeight);
        return y + rowHeight;
    }

    private int MeasureRouteCardHeight(RouteCard item, int width)
    {
        var padX = LogicalToDeviceUnits(11);
        var padY = LogicalToDeviceUnits(8);
        var titleH = LogicalToDeviceUnits(17);
        var countryH = LogicalToDeviceUnits(18);
        var gap1 = LogicalToDeviceUnits(2);
        var gap2 = LogicalToDeviceUnits(3);
        var innerW = Math.Max(40, width - padX * 2);

        var detailMeasured = TextRenderer.MeasureText(
            string.IsNullOrEmpty(item.Detail.Text) ? " " : item.Detail.Text,
            item.Detail.Font,
            new Size(innerW, int.MaxValue),
            TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPadding);
        var detailH = Math.Max(LogicalToDeviceUnits(15), detailMeasured.Height);

        return padY + titleH + gap1 + countryH + gap2 + detailH + padY;
    }

    private void ApplyRouteCardLayout(RouteCard item, int x, int y, int width, int height)
    {
        var padX = LogicalToDeviceUnits(11);
        var padY = LogicalToDeviceUnits(8);
        var titleH = LogicalToDeviceUnits(17);
        var countryH = LogicalToDeviceUnits(18);
        var gap1 = LogicalToDeviceUnits(2);
        var gap2 = LogicalToDeviceUnits(3);
        var dotSize = LogicalToDeviceUnits(10);
        var dotGap = LogicalToDeviceUnits(6);
        var innerW = Math.Max(40, width - padX * 2);

        item.Dot.Bounds = new Rectangle(padX, padY + (titleH - dotSize) / 2, dotSize, dotSize);
        var titleX = padX + dotSize + dotGap;
        item.Title.Bounds = new Rectangle(titleX, padY, Math.Max(20, padX + innerW - titleX), titleH);

        var countryY = padY + titleH + gap1;
        item.Country.Bounds = new Rectangle(padX, countryY, innerW, countryH);

        var detailY = countryY + countryH + gap2;
        var detailH = Math.Max(LogicalToDeviceUnits(15), height - detailY - padY);
        item.Detail.Bounds = new Rectangle(padX, detailY, innerW, detailH);

        item.Card.Bounds = new Rectangle(x, y, width, height);
    }

    private void LayoutFooter()
    {
        var padX = LogicalToDeviceUnits(12);
        var btnY = Math.Max(0, (footer.Height - refresh.Height) / 2);
        var btnX = Math.Max(padX, footer.ClientSize.Width - padX - refresh.Width);
        refresh.Location = new Point(btnX, btnY);

        var labelW = Math.Max(0, btnX - padX - LogicalToDeviceUnits(8));
        autoRefreshLabel.Bounds = new Rectangle(padX, 0, labelW, footer.Height);
    }

    private void OnFooterPaint(object? sender, PaintEventArgs e)
    {
        using var pen = new Pen(theme.Divider, 1f);
        e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
    }

    private void FitToScreen(Screen screen, Point? anchor = null)
    {
        var area = screen.WorkingArea;
        var desiredClientHeight = content.Height + footer.Height;
        var chrome = Height - ClientSize.Height;
        var maxClientHeight = Math.Max(1, area.Height - chrome - LogicalToDeviceUnits(24));
        var targetClientHeight = Math.Min(desiredClientHeight, maxClientHeight);

        if (ClientSize.Height != targetClientHeight)
        {
            ClientSize = new Size(ClientSize.Width, targetClientHeight);
            ReflowLayout();
        }

        var margin = LogicalToDeviceUnits(12);
        if (anchor is { } pt)
        {
            var x = Math.Clamp(pt.X - Width / 2, area.Left + margin, Math.Max(area.Left + margin, area.Right - Width - margin));
            var y = Math.Clamp(pt.Y - Height - margin, area.Top + margin, Math.Max(area.Top + margin, area.Bottom - Height - margin));
            Location = new Point(x, y);
            return;
        }

        Location = new Point(
            Math.Max(area.Left, area.Right - Width - margin),
            Math.Max(area.Top, area.Bottom - Height - margin));
    }

    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (isDisposed || !IsHandleCreated)
            return;

        if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color)
            BeginInvoke(ApplyTheme);
    }

    private void ApplyTheme()
    {
        if (isDisposed)
            return;

        theme = FluentTheme.FromWindows();
        BackColor = theme.WindowBackground;
        ForeColor = theme.TextPrimary;
        scroll.BackColor = theme.WindowBackground;
        content.BackColor = theme.WindowBackground;
        footer.BackColor = theme.FooterBackground;
        autoRefreshLabel.BackColor = theme.FooterBackground;
        autoRefreshLabel.ForeColor = theme.TextTertiary;
        refresh.Theme = theme;

        codexHeader.Theme = theme;
        antigravityHeader.Theme = theme;
        routeHeader.Theme = theme;
        limitStatusBanner.Theme = theme;
        antigravityStatusBanner.Theme = theme;

        foreach (var card in codexCards)
            ApplyThemeToQuotaCard(card);
        foreach (var card in antigravityCards)
            ApplyThemeToQuotaCard(card);
        foreach (var card in routeCards)
        {
            card.Card.Theme = theme;
            card.Title.ForeColor = theme.TextPrimary;
            card.Detail.ForeColor = theme.TextSecondary;
        }

        if (IsHandleCreated)
            Win11Dwm.ApplyToWindow(Handle, theme);

        footer.Invalidate();
        Invalidate(true);
    }

    private void ApplyThemeToQuotaCard(QuotaCard card)
    {
        card.Card.Theme = theme;
        card.Title.ForeColor = theme.TextPrimary;
        card.Reset.ForeColor = theme.TextSecondary;
        card.Bar.Theme = theme;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !isDisposed)
        {
            isDisposed = true;
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
            hints.Dispose();
            fonts.Dispose();
        }

        base.Dispose(disposing);
    }

    private sealed record QuotaCard(
        FluentCard Card,
        Label Title,
        Label Value,
        FluentProgressBar Bar,
        Label Reset);

    private sealed record RouteCard(
        FluentCard Card,
        FluentStatusDot Dot,
        Label Title,
        Label Country,
        Label Detail);
}
