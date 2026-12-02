using System;
using System.Windows;
using System.Windows.Controls;
using Flowmodoro.Models;
using Flowmodoro.Services;
using Flowmodoro.Views.Tabs;
using TextBox = System.Windows.Controls.TextBox;

namespace Flowmodoro.Views;

public partial class DashboardWindow : Window
{
    private readonly StorageService _storage;
    private readonly TimerEngine _engine;
    private readonly HudWindow _hudWindow;
    private readonly AmbientAudioService? _ambientAudio;
    private bool _isInitializing = true;
    private bool _allowClose;

    // Direct forwarding properties for VisualSnapshotService & external callers
    public ScrollViewer HistoryView => HistoryViewControl.ScrollViewer;
    public ScrollViewer TestArenaView => TestArenaViewControl.ScrollViewer;
    public TestArenaTabView TestArenaControl => TestArenaViewControl;
    public ScrollViewer SettingsView => SettingsViewControl.ScrollViewer;
    public Border PanelTrimFocus => HistoryViewControl.PanelTrimFocus;
    public TextBox TxtTrimMinutes => HistoryViewControl.TxtTrimMinutes;
    public TextBlock TxtTrimPreview => HistoryViewControl.TxtTrimPreview;

    public static string GetScoutPortalUrl(ScheduledTestItem test) => TestArenaCoordinator.GetScoutPortalUrl(test);

    public DashboardWindow(StorageService storage, TimerEngine engine, HudWindow hudWindow,
        AmbientAudioService? ambientAudio = null, Action? requestSettingsSave = null)
    {
        InitializeComponent();
        this.Icon = IconHelper.GetWindowIconSource();
        FitInitialSizeToWorkArea();

        _storage = storage;
        _engine = engine;
        _hudWindow = hudWindow;
        _ambientAudio = ambientAudio;

        // Initialize componentized tab views
        HistoryViewControl.Initialize(_storage, _engine, _hudWindow);
        TestArenaViewControl.Initialize(_storage, _engine);
        StateChanged += (_, _) => TestArenaViewControl.RefreshIfVisible();
        SettingsViewControl.Initialize(_storage, _hudWindow, _engine, _ambientAudio,
            onDataChanged: () => RefreshData(),
            onModulesChanged: SyncModuleVisibility,
            requestSettingsSave: requestSettingsSave);

        SyncModuleVisibility();

        this.Closing += (s, e) =>
        {
            if (!_allowClose)
            {
                e.Cancel = true;
                this.Hide();
            }
        };

        this.Loaded += (s, e) =>
        {
            ApplyResponsiveLayout();
            RefreshData();
            _isInitializing = false;
        };

        this.SizeChanged += (s, e) => ApplyResponsiveLayout();

        this.IsVisibleChanged += (s, e) =>
        {
            if (this.IsVisible)
            {
                UpdateHeaderGreeting();
                RefreshData();
            }
        };

        _engine.Tick += () =>
        {
            if (this.IsVisible && HistoryViewControl.Visibility == Visibility.Visible)
            {
                Dispatcher.Invoke(() =>
                {
                    UpdateHeaderGreeting();
                    HistoryViewControl.UpdateLiveMetricCards();
                });
            }
        };

        _engine.StateChanged += () =>
        {
            if (HistoryViewControl.IsVisible)
                Dispatcher.Invoke(RefreshData);
        };

        _engine.StudyDayChanged += () =>
        {
            if (IsVisible && HistoryViewControl.IsVisible)
                RefreshData();
        };

        _engine.FirstBloodUnlocked += () =>
        {
            if (this.IsVisible && HistoryViewControl.Visibility == Visibility.Visible)
            {
                Dispatcher.Invoke(() =>
                {
                    UpdateHeaderGreeting();
                    HistoryViewControl.UpdateLiveMetricCards();
                });
            }
        };
    }

    // --- WINDOW CHROME CONTROLS ---

    private bool? _lastCompactLayout;

    private void ApplyResponsiveLayout()
    {
        double w = ActualWidth > 0 ? ActualWidth : Width;
        double h = ActualHeight > 0 ? ActualHeight : Height;
        bool compact = w < 900 || h < 740;
        if (_lastCompactLayout == compact) return;
        _lastCompactLayout = compact;

        if (TitleBarRow != null) TitleBarRow.Height = new GridLength(compact ? 54 : 62);
        if (TitleBarBorder != null) TitleBarBorder.Padding = compact ? new Thickness(20, 0, 10, 0) : new Thickness(28, 0, 14, 0);

        HistoryViewControl?.ApplyResponsiveLayout(compact);
        SettingsViewControl?.ApplyResponsiveLayout(compact);
    }

    private void FitInitialSizeToWorkArea()
    {
        var workArea = SystemParameters.WorkArea;
        if (workArea.Width <= 0 || workArea.Height <= 0) return;

        double maxInitialWidth = Math.Max(MinWidth, workArea.Width - 40);
        double maxInitialHeight = Math.Max(MinHeight, workArea.Height - 40);

        if (Width > maxInitialWidth) Width = maxInitialWidth;
        if (Height > maxInitialHeight) Height = maxInitialHeight;
    }

    private void BtnMinimize_Click(object sender, RoutedEventArgs e)
    {
        this.WindowState = WindowState.Minimized;
    }

    private void BtnMaximize_Click(object sender, RoutedEventArgs e)
    {
        this.WindowState = this.WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;
    }

    private void BtnCloseWindow_Click(object sender, RoutedEventArgs e)
    {
        this.Hide();
    }

    internal void ForceClose()
    {
        _allowClose = true;
        Close();
    }

    private void UpdateHeaderGreeting()
    {
        int hour = DateTime.Now.Hour;
        string greeting = hour < 12
            ? "good morning · keep the ink wet"
            : (hour < 18 ? "good afternoon · keep the ink wet" : "good evening · keep the ink wet");
        TxtHeaderGreeting.Text = greeting;
    }

    // --- TAB SWITCHING & REFRESH ---

    private void Tab_Checked(object sender, RoutedEventArgs e)
    {
        if (_isInitializing || HistoryViewControl == null || SettingsViewControl == null || TestArenaViewControl == null) return;

        if (TabHistory.IsChecked == true)
        {
            HistoryViewControl.Visibility = Visibility.Visible;
            SettingsViewControl.Visibility = Visibility.Collapsed;
            TestArenaViewControl.Visibility = Visibility.Collapsed;
            RefreshData();
        }
        else if (TabTestArena.IsChecked == true)
        {
            HistoryViewControl.Visibility = Visibility.Collapsed;
            SettingsViewControl.Visibility = Visibility.Collapsed;
            TestArenaViewControl.Visibility = Visibility.Visible;
        }
        else
        {
            SettingsViewControl.LoadSettingsUi();
            HistoryViewControl.Visibility = Visibility.Collapsed;
            SettingsViewControl.Visibility = Visibility.Visible;
            TestArenaViewControl.Visibility = Visibility.Collapsed;
        }
    }

    public void SyncModuleVisibility()
    {
        if (_storage == null) return;

        bool showTestArena = _storage.Settings.TestArenaEnabled;
        if (TabTestArena != null)
        {
            TabTestArena.Visibility = showTestArena ? Visibility.Visible : Visibility.Collapsed;
            if (!showTestArena && TabTestArena.IsChecked == true)
            {
                TabHistory.IsChecked = true;
            }
        }

        HistoryViewControl?.SyncModuleVisibility();
    }

    public void RefreshData()
    {
        UpdateHeaderGreeting();
        SyncModuleVisibility();
        HistoryViewControl?.RefreshData();
    }
}
