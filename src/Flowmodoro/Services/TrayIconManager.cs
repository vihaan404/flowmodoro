using System;
using System.Windows.Forms;
using Flowmodoro.Models;

namespace Flowmodoro.Services;

public class TrayIconManager : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly TimerEngine _engine;
    private readonly Action _onOpenDashboard;
    private readonly Action _onToggleHud;
    private readonly Action _onExit;

    public NotifyIcon NotifyIcon => _notifyIcon;

    public TrayIconManager(
        TimerEngine engine,
        Action onToggleHud,
        Action onOpenDashboard,
        Action onExit)
    {
        _engine = engine;
        _onToggleHud = onToggleHud;
        _onOpenDashboard = onOpenDashboard;
        _onExit = onExit;

        _notifyIcon = new NotifyIcon
        {
            Icon = IconHelper.GetAppIcon(),
            Text = "Flowmodoro: Idle",
            Visible = true
        };

        _notifyIcon.DoubleClick += (s, e) => _onToggleHud();

        BuildContextMenu();

        _engine.Tick += UpdateTooltip;
        _engine.StateChanged += UpdateTooltip;
    }

    private void BuildContextMenu()
    {
        var menu = new ContextMenuStrip();

        var toggleHudItem = new ToolStripMenuItem("Show / Hide Widget", null, (s, e) => _onToggleHud());
        var dashboardItem = new ToolStripMenuItem("History & Dashboard", null, (s, e) => _onOpenDashboard());

        var quickStartItem = new ToolStripMenuItem("Start Focus", null, (s, e) => _engine.StartFocus());
        var quickBreakItem = new ToolStripMenuItem("Take Break", null, (s, e) => _engine.TakeBreak());
        var quickResetItem = new ToolStripMenuItem("Reset Timer", null, (s, e) => _engine.Reset());

        var separator = new ToolStripSeparator();
        var exitItem = new ToolStripMenuItem("Exit Flowmodoro", null, (s, e) => _onExit());

        menu.Items.AddRange(new ToolStripItem[]
        {
            toggleHudItem,
            dashboardItem,
            new ToolStripSeparator(),
            quickStartItem,
            quickBreakItem,
            quickResetItem,
            separator,
            exitItem
        });

        _notifyIcon.ContextMenuStrip = menu;
    }

    private string _lastTooltip = "Flowmodoro: Idle";

    private void UpdateTooltip()
    {
        string stateText = _engine.CurrentState switch
        {
            TimerState.Focus => $"Focus: {_engine.GetFormattedDisplayTime()}",
            TimerState.Paused => $"Paused: {_engine.GetFormattedDisplayTime()}",
            TimerState.Break => $"Break: {_engine.GetFormattedDisplayTime()}",
            TimerState.Drift => $"Drift: {_engine.GetFormattedDisplayTime()}",
            _ => "Idle"
        };

        string fullText = $"Flowmodoro - {stateText}";
        if (fullText.Length >= 64) fullText = fullText.Substring(0, 63); // Win32 tooltip limit
        if (fullText == _lastTooltip) return;
        _lastTooltip = fullText;
        _notifyIcon.Text = fullText;
    }

    public void Dispose()
    {
        _engine.Tick -= UpdateTooltip;
        _engine.StateChanged -= UpdateTooltip;
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
    }
}
