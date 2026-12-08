namespace LimitMonitor;

internal sealed record Reading<T>(T Value, DateTimeOffset At);

internal sealed class MonitorContext : ApplicationContext
{
    private const string AppName = "Монитор лимитов и сети";

    private readonly MonitorForm form = new();
    private readonly TaskbarWidgetForm taskbarWidget = new();
    private readonly NotifyIcon tray = new();
    private readonly ContextMenuStrip menu = new();
    private readonly System.Windows.Forms.Timer refreshTimer = new() { Interval = 5 * 60_000 };
    private readonly System.Windows.Forms.Timer routeTimer = new() { Interval = 30_000 };
    private readonly System.Windows.Forms.Timer displayTimer = new() { Interval = 5_000 };
    private readonly CancellationTokenSource lifetime = new();
    private readonly Icon icon;
    private readonly FluentFonts menuFonts = new();
    private string? limitsPause = Egress.UnknownIpPause;
    private Reading<IReadOnlyList<LimitWindow>>? lastLimits;
    private Reading<IReadOnlyList<AntigravityWindow>>? lastAntigravityLimits;
    private Reading<ExitCountry>? lastChatGpt;
    private Reading<ExitCountry>? lastAntigravity;
    private string? limitsError;
    private string? antigravityLimitsError;
    private string? chatGptError;
    private string? antigravityError;
    private bool routesEnabled = true;
    private bool refreshing;
    private bool refreshingLimits;
    private bool refreshingAntigravityLimits;
    private bool refreshingChatGpt;
    private bool refreshingAntigravity;
    private bool refreshPending;
    private bool disposed;
    private readonly bool openOnStart;

    public MonitorContext(bool openOnStart)
    {
        this.openOnStart = openOnStart;
        using var iconStream = typeof(MonitorContext).Assembly.GetManifestResourceStream("LimitMonitor.ico");
        icon = iconStream is null ? (Icon)SystemIcons.Information.Clone() : new Icon(iconStream);
        form.Icon = icon;
        menu.Items.Add("Открыть", null, (_, _) => OpenPanel());
        menu.Items.Add("Обновить", null, async (_, _) => await RefreshAsync());
        var showRoutes = new ToolStripMenuItem("Показывать страну выхода") { CheckOnClick = true, Checked = true };
        showRoutes.CheckedChanged += (_, _) =>
        {
            routesEnabled = showRoutes.Checked;
            Render();
        };
        menu.Items.Add(showRoutes);
        menu.Items.Add(new ToolStripSeparator());
        var showWidget = new ToolStripMenuItem("Виджет на панели задач") { CheckOnClick = true, Checked = true };
        var dockLeft = new ToolStripMenuItem("Виджет слева (у погоды)") { CheckOnClick = true, Checked = false };
        showWidget.CheckedChanged += (_, _) =>
        {
            taskbarWidget.WidgetEnabled = showWidget.Checked;
            dockLeft.Enabled = showWidget.Checked;
        };
        dockLeft.CheckedChanged += (_, _) =>
        {
            taskbarWidget.DockMode = dockLeft.Checked
                ? TaskbarWidgetDock.LeftNearWeather
                : TaskbarWidgetDock.RightNearTray;
        };
        menu.Items.Add(showWidget);
        menu.Items.Add(dockLeft);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Выход", null, (_, _) => ExitThread());
        FluentMenuRenderer.ApplyTo(menu, FluentTheme.FromWindows(), menuFonts);
        menu.Opening += (_, _) => FluentMenuRenderer.ApplyTo(menu, FluentTheme.FromWindows(), menuFonts);
        menu.Opened += (_, _) =>
        {
            if (menu.IsHandleCreated)
                Win11Dwm.ApplyToPopup(menu.Handle, FluentTheme.FromWindows());
        };
        tray.Icon = icon;
        tray.Text = AppName;
        tray.ContextMenuStrip = menu;
        tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) OpenPanel(); };
        tray.Visible = true;

        form.RefreshRequested += async (_, _) => await RefreshAsync();
        taskbarWidget.PanelToggleRequested += (_, _) => TogglePanelFromWidget();
        taskbarWidget.ContextMenuRequested += (_, pt) => menu.Show(pt);
        refreshTimer.Tick += async (_, _) => await RefreshAsync();
        routeTimer.Tick += async (_, _) => await RefreshAsync(updateLimits: false);
        displayTimer.Tick += (_, _) => Render();
        Application.Idle += Start;
    }

    private async void Start(object? sender, EventArgs e)
    {
        Application.Idle -= Start;
        taskbarWidget.Start();
        if (openOnStart)
            OpenPanel();

        refreshTimer.Start();
        routeTimer.Start();
        displayTimer.Start();
        await RefreshAsync();
    }

    private void OpenPanel()
    {
        Render();
        form.Open();
    }

    private void TogglePanelFromWidget()
    {
        Render();
        form.Toggle(taskbarWidget.GetAnchorPoint());
    }

    private async Task RefreshAsync(bool updateLimits = true)
    {
        if (lifetime.IsCancellationRequested)
            return;

        if (refreshing)
        {
            refreshPending |= updateLimits;
            return;
        }

        refreshing = true;
        try
        {
            do
            {
                refreshPending = false;
                refreshingChatGpt = refreshingAntigravity = true;
                Render();

                await Task.WhenAll(UpdateRouteAsync(chatGpt: true, lifetime.Token),
                    UpdateRouteAsync(chatGpt: false, lifetime.Token));
                if (lifetime.IsCancellationRequested)
                    return;

                var wasPaused = limitsPause is not null;
                limitsPause = Egress.LimitsPauseReason(
                    chatGptError is null ? lastChatGpt?.Value.Code : null,
                    antigravityError is null ? lastAntigravity?.Value.Code : null);

                if (limitsPause is not null)
                {
                    lastLimits = null;
                    lastAntigravityLimits = null;
                }
                else if (updateLimits || wasPaused)
                {
                    refreshingLimits = refreshingAntigravityLimits = true;
                    Render();
                    await Task.WhenAll(UpdateLimitsAsync(lifetime.Token), UpdateAntigravityLimitsAsync(lifetime.Token));
                }

                updateLimits = true;
            }
            while (refreshPending && !lifetime.IsCancellationRequested);
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        finally
        {
            refreshing = false;
            if (!lifetime.IsCancellationRequested)
                Render();
        }
    }

    private async Task UpdateLimitsAsync(CancellationToken token)
    {
        var result = await Task.Run(() => CodexLimits.ReadAsync(token), token);
        if (token.IsCancellationRequested)
            return;

        if (result.Value is not null)
            lastLimits = new(result.Value, DateTimeOffset.UtcNow);
        limitsError = result.Error;
        refreshingLimits = false;
        Render();
    }

    private async Task UpdateAntigravityLimitsAsync(CancellationToken token)
    {
        var result = await Task.Run(() => AntigravityLimits.ReadAsync(token), token);
        if (token.IsCancellationRequested)
            return;

        if (result.Value is not null)
            lastAntigravityLimits = new(result.Value, DateTimeOffset.UtcNow);
        antigravityLimitsError = result.Error;
        refreshingAntigravityLimits = false;
        Render();
    }

    private async Task UpdateRouteAsync(bool chatGpt, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(14));
        try
        {
            var requestToken = deadline.Token;
            var probe = Task.Run(() => chatGpt ? Egress.ReadChatGptAsync(requestToken) : Egress.ReadAntigravityAsync(requestToken), requestToken);
            var result = await probe.WaitAsync(requestToken);
            if (!token.IsCancellationRequested)
                SetRouteResult(chatGpt, result);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (OperationCanceledException)
        {
            SetRouteResult(chatGpt, ProbeResult<ExitCountry>.Failure("Время ожидания ответа истекло"));
        }
        finally
        {
            if (chatGpt)
                refreshingChatGpt = false;
            else
                refreshingAntigravity = false;

            if (!lifetime.IsCancellationRequested)
                Render();
        }
    }

    private void SetRouteResult(bool chatGpt, ProbeResult<ExitCountry> result)
    {
        if (chatGpt)
        {
            if (result.Value is not null)
                lastChatGpt = new(result.Value, DateTimeOffset.UtcNow);
            chatGptError = result.Error;
        }
        else
        {
            if (result.Value is not null)
                lastAntigravity = new(result.Value, DateTimeOffset.UtcNow);
            antigravityError = result.Error;
        }
    }

    private void Render()
    {
        form.SetRefreshing(refreshing);
        form.SetLimits(lastLimits, limitsPause ?? limitsError, refreshingLimits);
        form.SetAntigravityLimits(lastAntigravityLimits, limitsPause ?? antigravityLimitsError, refreshingAntigravityLimits);
        form.SetRoute(0, lastChatGpt, chatGptError, refreshingChatGpt, routesEnabled);
        form.SetRoute(1, lastAntigravity, antigravityError, refreshingAntigravity, routesEnabled);
        taskbarWidget.UpdateState(
            lastLimits,
            limitsError,
            refreshingLimits,
            lastAntigravityLimits,
            antigravityLimitsError,
            refreshingAntigravityLimits,
            lastChatGpt,
            chatGptError,
            lastAntigravity,
            antigravityError,
            refreshingChatGpt || refreshingAntigravity,
            routesEnabled,
            limitsPause);

        var now = DateTimeOffset.UtcNow;
        var percentages = lastLimits?.Value.Where(window => window.ResetsAt is null || window.ResetsAt > now)
            .Select(window => $"{MonitorForm.FormatDuration(window.DurationMinutes, 0)}: {window.Remaining}%")
            .ToArray() ?? [];
        var tooltip = limitsError is null ? "Codex " + string.Join(" · ", percentages) : "Codex: данные требуют обновления";
        var trayText = limitsPause ?? (percentages.Length == 0 ? AppName : tooltip);
        tray.Text = trayText[..Math.Min(trayText.Length, 63)];
    }

    protected override void ExitThreadCore()
    {
        if (disposed)
            return;

        lifetime.Cancel();
        taskbarWidget.Hide();
        tray.Visible = false;
        base.ExitThreadCore();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !disposed)
        {
            disposed = true;
            Application.Idle -= Start;
            lifetime.Cancel();
            refreshTimer.Dispose();
            routeTimer.Dispose();
            displayTimer.Dispose();
            tray.Dispose();
            menu.Dispose();
            form.Dispose();
            taskbarWidget.Dispose();
            icon.Dispose();
            menuFonts.Dispose();
            lifetime.Dispose();
        }

        base.Dispose(disposing);
    }
}
