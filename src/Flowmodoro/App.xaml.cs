using System;
using System.IO;
using System.Threading;
using System.Windows;
using Microsoft.Win32;
using Flowmodoro.Models;
using Flowmodoro.Services;
using Flowmodoro.Views;
using Application = System.Windows.Application;

namespace Flowmodoro;

public partial class App : Application
{
    internal static bool SuppressStartupForTests { get; set; }

    private static Mutex? _singleInstanceMutex;
    private static EventWaitHandle? _wakeEvent;
    private static EventWaitHandle? _closeEvent;

    private bool _ownsMutex = false;
    private bool _isExiting = false;
    private bool _isSessionLocked = false;
    private bool _pendingWakeMomentumOnUnlock = false;
    private bool _pendingStudyDayMomentumOnUnlock;
    private DateTime? _lastSuspendUtc = null;

    private StorageService? _storage;
    private SettingsSaveDebouncer? _settingsSaveDebouncer;
    private TimerEngine? _engine;
    private NotificationService? _notifications;
    private AmbientAudioService? _ambientAudio;
    private HudWindow? _hudWindow;
    private DashboardWindow? _dashboardWindow;
    private TrayIconManager? _trayManager;

    public static void Log(string message)
    {
        try
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Flowmodoro");
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "flowmodoro.log"), $"[{DateTime.UtcNow:O}] {message}\n");
        }
        catch { }
    }

    public App()
    {
        AppDomain.CurrentDomain.UnhandledException += (s, e) => Log($"UnhandledException: {e.ExceptionObject}");
        DispatcherUnhandledException += (s, e) => Log($"DispatcherUnhandledException: {e.Exception}");
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        if (SuppressStartupForTests)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            return;
        }

        // Initialize Profile / Environment (live vs. custom)
        AppEnvironment.Initialize(e.Args);

        Log($"OnStartup started. Profile={AppEnvironment.ProfileName}, Exe={Environment.ProcessPath}");
        // 0. CLI Snapshot Suite Routing (Runs standalone without UI or single-instance mutex lock)
        if (e.Args.Length > 0 && Array.Exists(e.Args, a => a == "--snapshot-all" || a == "-s" || a == "--snapshot-readme"))
        {
            try
            {
                if (Array.Exists(e.Args, a => a == "--snapshot-readme"))
                    VisualSnapshotService.ExecuteReadmeAssets(e.Args);
                else
                    VisualSnapshotService.Execute(e.Args);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Snapshot failed: {ex.Message}");
            }
            Shutdown(0);
            return;
        }

        // 1. Single Instance Check
        _singleInstanceMutex = new Mutex(true, AppEnvironment.MutexName, out bool isNewInstance);
        _ownsMutex = isNewInstance;
        if (!isNewInstance)
        {
            // Another instance of this profile is already running -> Signal it to show Dashboard/HUD and exit
            try
            {
                using var wakeEvent = EventWaitHandle.OpenExisting(AppEnvironment.WakeEventName);
                wakeEvent.Set();
            }
            catch { }

            Shutdown();
            return;
        }

        try
        {
            _wakeEvent = new EventWaitHandle(false, EventResetMode.AutoReset, AppEnvironment.WakeEventName);
            ThreadPool.RegisterWaitForSingleObject(_wakeEvent, (state, timedOut) =>
            {
                Dispatcher.InvokeAsync(() =>
                {
                    _hudWindow?.Show();
                    _hudWindow?.EnsureTopmost();
                    OpenDashboard();
                });
            }, null, -1, false);
        }
        catch { }

        try
        {
            _closeEvent = new EventWaitHandle(false, EventResetMode.AutoReset, AppEnvironment.CloseEventName);
            _closeEvent.Reset();
            ThreadPool.RegisterWaitForSingleObject(_closeEvent, (state, timedOut) =>
            {
                Dispatcher.InvokeAsync(ExitApplication);
            }, null, -1, false);
        }
        catch { }

        base.OnStartup(e);

        // Keep app alive even when windows are hidden (Tray app architecture)
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        // 2. Initialize Services
        SoundHelper.Initialize(AppEnvironment.DataDirectory);
        _storage = new StorageService(AppEnvironment.DataDirectory);
        _settingsSaveDebouncer = new SettingsSaveDebouncer(_storage);
        _engine = new TimerEngine(_storage);
        _notifications = new NotificationService(_storage.Settings);
        _ambientAudio = new AmbientAudioService(_storage, _engine, requestSettingsSave: _settingsSaveDebouncer.RequestSave);

        // 3. Initialize Windows
        _hudWindow = new HudWindow(
            _engine,
            _storage,
            _notifications,
            OpenDashboard,
            _ambientAudio
        );

        _dashboardWindow = new DashboardWindow(
            _storage,
            _engine,
            _hudWindow,
            _ambientAudio,
            _settingsSaveDebouncer.RequestSave
        );

        // 4. Initialize Tray Icon
        _trayManager = new TrayIconManager(
            _engine,
            ToggleHud,
            OpenDashboard,
            ExitApplication
        );

        _notifications.SetNotifyIcon(_trayManager.NotifyIcon);

        // 4b. Surface any automatic data recovery or interrupted focus session recovery
        if (!string.IsNullOrEmpty(_storage.LastRecoveryWarning))
        {
            _notifications.Notify("Data Backup Restored", _storage.LastRecoveryWarning);
        }

        var recoveredFocus = _engine.RecoverInterruptedFocusSession();
        if (recoveredFocus != null)
        {
            double ratio = recoveredFocus.Ratio > 0 ? recoveredFocus.Ratio : (_storage.Settings.FocusToBreakRatio > 0 ? _storage.Settings.FocusToBreakRatio : 5.0);
            long earnedBreakMs = _storage.Settings.VaultEnabled ? (long)(recoveredFocus.FocusDurationMs / ratio) : 0;
            string vaultSuffix = earnedBreakMs > 0 ? $" (+{TimerEngine.FormatMinutes(earnedBreakMs)} banked to Vault)." : ".";
            _notifications.Notify(
                "Focus Session Recovered",
                $"Recovered {TimerEngine.FormatMinutes(recoveredFocus.FocusDurationMs)} from an interrupted session{vaultSuffix}");
        }

        _engine.StudyDayChanged += OnStudyDayChanged;

        // 5. Subscribe to System Power & Session Events (Sleep / Hibernate / Morning Wake)
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.SessionSwitch += OnSessionSwitch;

        // 6. Sync Windows Startup Registry if enabled
        if (_storage.Settings.StartWithWindows)
        {
            StartupHelper.SetStartup(true);
        }

        // 7. Show HUD and apply startup momentum (Warmup + Auto-Unroll Tasks)
        _hudWindow.Show();
        _hudWindow.ApplyStartupMomentum();

        // On a brand-new install, open the Dashboard once so first-time users immediately see the app
        if (_storage.IsFreshInstall)
        {
            OpenDashboard();
        }
    }

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Suspend)
        {
            DateTime suspendUtc = DateTime.UtcNow;
            try
            {
                // Bounded timeout so we flush session state cleanly without ever deadlocking Windows sleep
                Dispatcher.Invoke(() =>
                {
                    _lastSuspendUtc = suspendUtc;
                    _engine?.HandleSystemSuspend();
                }, System.Windows.Threading.DispatcherPriority.Send, System.Threading.CancellationToken.None, TimeSpan.FromSeconds(2));
            }
            catch (Exception ex)
            {
                Log($"[PowerMode] Suspend flush skipped/timed out: {ex.Message}");
            }
        }
        else if (e.Mode == PowerModes.Resume)
        {
            Dispatcher.InvokeAsync(() =>
            {
                _hudWindow?.EnsureTopmost();
                bool wasLongSleep = _lastSuspendUtc.HasValue && (DateTime.UtcNow - _lastSuspendUtc.Value).TotalMinutes >= 15;
                _lastSuspendUtc = null;

                if (_isSessionLocked)
                {
                    if (wasLongSleep)
                    {
                        _pendingWakeMomentumOnUnlock = true;
                    }
                    return;
                }

                HandleWakeOrUnlock(wasLongSleep);
            });
        }
    }

    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        if (e.Reason == SessionSwitchReason.SessionLock)
        {
            DateTime lockUtc = DateTime.UtcNow;
            Dispatcher.InvokeAsync(() =>
            {
                _isSessionLocked = true;
                _lastSuspendUtc ??= lockUtc;
            });
        }
        else if (e.Reason == SessionSwitchReason.SessionUnlock)
        {
            Dispatcher.InvokeAsync(() =>
            {
                _isSessionLocked = false;
                _hudWindow?.EnsureTopmost();
                bool wasLongAway = _pendingWakeMomentumOnUnlock ||
                    (_lastSuspendUtc.HasValue && (DateTime.UtcNow - _lastSuspendUtc.Value).TotalMinutes >= 15);
                _pendingWakeMomentumOnUnlock = false;
                _lastSuspendUtc = null;
                HandleWakeOrUnlock(wasLongAway);
            });
        }
    }

    private void HandleWakeOrUnlock(bool wasLongAway)
    {
        if (_engine == null || _hudWindow == null) return;

        bool changedStudyDay = _engine.ProcessStudyDay();
        if (_pendingStudyDayMomentumOnUnlock || (!changedStudyDay && wasLongAway && _engine.CurrentState == TimerState.Idle))
        {
            _pendingStudyDayMomentumOnUnlock = false;
            _engine.ResetWakeTime();
            ShowStudyMomentum();
        }

        _engine.EnsureTimerRunningIfNeeded();
    }

    private void OnStudyDayChanged()
    {
        if (_isSessionLocked)
        {
            _pendingStudyDayMomentumOnUnlock = true;
            return;
        }

        _pendingStudyDayMomentumOnUnlock = false;
        ShowStudyMomentum(showHud: false);
    }

    private void ShowStudyMomentum(bool showHud = true)
    {
        if (_hudWindow == null) return;

        _hudWindow.UpdateVaultDisplay();
        if (showHud)
            _hudWindow.Show();
        _hudWindow.ApplyStartupMomentum();
    }

    private void ToggleHud()
    {
        if (_hudWindow == null) return;

        if (_hudWindow.IsVisible)
        {
            _hudWindow.Hide();
        }
        else
        {
            _hudWindow.Show();
            _hudWindow.Activate();
        }
    }

    private void OpenDashboard()
    {
        if (_dashboardWindow == null) return;

        if (_dashboardWindow.WindowState == WindowState.Minimized)
        {
            _dashboardWindow.WindowState = WindowState.Normal;
        }

        _dashboardWindow.Show();
        _dashboardWindow.Activate();
        _dashboardWindow.Topmost = true;
        _dashboardWindow.Topmost = false;
        _dashboardWindow.Focus();
        _dashboardWindow.RefreshData();
    }

    private void ExitApplication()
    {
        Log($"ExitApplication called. IsExiting={_isExiting}. Reason stack:\n{Environment.StackTrace}");
        if (_isExiting) return;
        _isExiting = true;

        try
        {
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            SystemEvents.SessionSwitch -= OnSessionSwitch;
        }
        catch { }

        try
        {
            _settingsSaveDebouncer?.Flush();
        }
        catch (Exception ex)
        {
            Log($"[Settings] Shutdown save failed: {ex.Message}");
        }

        try
        {
            _ambientAudio?.Dispose();
            _hudWindow?.Cleanup();
            _engine?.HandleSystemSuspend();
            _trayManager?.Dispose();
        }
        catch { }

        if (_ownsMutex && _singleInstanceMutex != null)
        {
            try
            {
                _singleInstanceMutex.ReleaseMutex();
            }
            catch { }
            _ownsMutex = false;
        }

        try
        {
            _singleInstanceMutex?.Dispose();
            _singleInstanceMutex = null;
            _wakeEvent?.Dispose();
            _wakeEvent = null;
            _closeEvent?.Dispose();
            _closeEvent = null;
        }
        catch { }

        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Log($"OnExit called. ExitCode={e.ApplicationExitCode}");
        ExitApplication();
        base.OnExit(e);
    }
}
