using System;

using System.Collections.Generic;

using System.Linq;

using System.Runtime.InteropServices;

using System.Windows;

using System.Windows.Controls;

using System.Windows.Input;

using System.Windows.Interop;

using System.Windows.Media;

using System.Windows.Media.Animation;

using System.Windows.Shapes;

using System.Windows.Threading;

using Microsoft.Win32;

using MouseEventArgs = System.Windows.Input.MouseEventArgs;

using KeyEventArgs = System.Windows.Input.KeyEventArgs;

using Color = System.Windows.Media.Color;

using ColorConverter = System.Windows.Media.ColorConverter;

using Border = System.Windows.Controls.Border;

using Cursors = System.Windows.Input.Cursors;

using Brushes = System.Windows.Media.Brushes;

using Panel = System.Windows.Controls.Panel;

using TextBox = System.Windows.Controls.TextBox;

using HorizontalAlignment = System.Windows.HorizontalAlignment;

using Application = System.Windows.Application;

using FontFamily = System.Windows.Media.FontFamily;

using Orientation = System.Windows.Controls.Orientation;

using Button = System.Windows.Controls.Button;

using Flowmodoro.Models;

using Flowmodoro.Services;



namespace Flowmodoro.Views;



public partial class HudWindow : Window

{

    [DllImport("user32.dll", SetLastError = true)]

    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);



    [DllImport("user32.dll", SetLastError = true)]

    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);



    [DllImport("user32.dll")]

    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);



    [DllImport("user32.dll", CharSet = CharSet.Auto)]

    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);



    [DllImport("user32.dll", SetLastError = true)]

    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);



    private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

    private const uint SWP_NOMOVE = 0x0002;

    private const uint SWP_NOSIZE = 0x0001;

    private const uint SWP_NOACTIVATE = 0x0010;

    private const uint SWP_NOOWNERZORDER = 0x0200;



    private const uint MONITOR_DEFAULTTONEAREST = 0x00000002;



    [StructLayout(LayoutKind.Sequential)]

    private struct RECT

    {

        public int Left;

        public int Top;

        public int Right;

        public int Bottom;

    }



    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]

    private struct MONITORINFO

    {

        public int cbSize;

        public RECT rcMonitor;

        public RECT rcWork;

        public uint dwFlags;

    }



    private const double ExpandedCardWidth = 404.0;

    private static readonly HudWindowMargins HudMargins = new(28.0, 20.0, 28.0, 32.0); // RootGrid Margin="28,20,28,32"

    private const double OuterHorizontalMargin = 56.0;

    private const double ExpandedWindowWidth = ExpandedCardWidth + OuterHorizontalMargin;

    private const double ExpandedHalfWidth = ExpandedWindowWidth / 2.0;

    private const double EstimatedExpandedWindowHeight = 232.0;



    private const int WM_HOTKEY = 0x0312;

    private const uint MOD_ALT = 0x0001;

    private const uint MOD_CONTROL = 0x0002;

    private const uint MOD_NOREPEAT = 0x4000;



    private const uint VK_SPACE = 0x20;

    private const uint VK_T = 0x54;

    private const uint VK_D = 0x44;

    private const uint VK_P = 0x50;

    private const uint VK_X = 0x58;



    private const int HOTKEY_ID_MAIN = 9001;         // Alt+X

    private const int HOTKEY_ID_TODOS = 9002;        // Ctrl+Alt+T

    private const int HOTKEY_ID_COMPLETE_TOP = 9003; // Ctrl+Alt+D

    private const int HOTKEY_ID_PAUSE = 9004;        // Ctrl+Alt+P



    // Washi & Sumi Urushi Lacquer Palette (Frozen Brushes for Zero Per-Tick GC Allocations)

    private static readonly SolidColorBrush BrushPaper = CreateFrozenBrush("#F4EEE3");

    private static readonly SolidColorBrush BrushPaperMuted = CreateFrozenBrush("#99F4EEE3");

    private static readonly SolidColorBrush BrushSeal = CreateFrozenBrush("#D2482A");

    private static readonly SolidColorBrush BrushSealLight = CreateFrozenBrush("#FF9B80");

    private static readonly SolidColorBrush BrushOchreLight = CreateFrozenBrush("#F0C66A");



    private static readonly SolidColorBrush BrushMainBorderDefault = CreateFrozenBrush("#1AFFFFFF");

    private static readonly SolidColorBrush BrushMainBorderGhost = CreateFrozenBrush("#26FFFFFF");

    private static readonly SolidColorBrush BrushFirstBloodBorder = CreateFrozenBrush("#66D2482A");



    // Status Pill Brushes (Matched to Hud.tsx)

    private static readonly SolidColorBrush BrushFlowPillBg = CreateFrozenBrush("#662F6B5A");

    private static readonly SolidColorBrush BrushFlowPillText = CreateFrozenBrush("#9FD8C0");

    private static readonly SolidColorBrush BrushFlowDot = CreateFrozenBrush("#7ED1AE");



    private static readonly SolidColorBrush BrushPausedPillBg = CreateFrozenBrush("#59C08A26");

    private static readonly SolidColorBrush BrushPausedPillText = CreateFrozenBrush("#F0E0BB");

    private static readonly SolidColorBrush BrushPausedDot = CreateFrozenBrush("#F0C66A");



    private static readonly SolidColorBrush BrushBreakPillBg = CreateFrozenBrush("#665F7348");

    private static readonly SolidColorBrush BrushBreakPillText = CreateFrozenBrush("#C8D9B0");

    private static readonly SolidColorBrush BrushBreakDot = CreateFrozenBrush("#9FC478");



    private static readonly SolidColorBrush BrushDriftPillBg = CreateFrozenBrush("#73D2482A");

    private static readonly SolidColorBrush BrushDriftPillText = CreateFrozenBrush("#FFD1C2");

    private static readonly SolidColorBrush BrushDriftDot = CreateFrozenBrush("#FF6B4A");



    private static readonly SolidColorBrush BrushIdlePillBg = CreateFrozenBrush("#14FFFFFF");

    private static readonly SolidColorBrush BrushIdlePillText = CreateFrozenBrush("#99F4EEE3");

    private static readonly SolidColorBrush BrushIdleDot = CreateFrozenBrush("#66F4EEE3");



    // HUD Button States

    private static readonly SolidColorBrush BrushBtnIdleBg = CreateFrozenBrush("#0DFFFFFF");

    private static readonly SolidColorBrush BrushBtnActiveBg = CreateFrozenBrush("#1FFFFFFF");

    private static readonly SolidColorBrush BrushBtnLockedBg = CreateFrozenBrush("#38D2482A");

    private static readonly SolidColorBrush BrushBtnIdleFg = CreateFrozenBrush("#E0F4EEE3");



    private static readonly LinearGradientBrush BrushMicroGradient = CreateFrozenGradient("#D2482A", "#F08A5D");



    private static SolidColorBrush CreateFrozenBrush(string hex)

    {

        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));

        brush.Freeze();

        return brush;

    }



    private static LinearGradientBrush CreateFrozenGradient(string startHex, string endHex)

    {

        var brush = new LinearGradientBrush

        {

            StartPoint = new System.Windows.Point(0, 0),

            EndPoint = new System.Windows.Point(1, 0)

        };

        brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(startHex), 0.0));

        brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(endHex), 1.0));

        brush.Freeze();

        return brush;

    }



    private readonly TimerEngine _engine;

    private readonly StorageService _storage;

    private readonly NotificationService _notifications;

    private readonly Action _openDashboardCallback;

    private readonly AmbientAudioService _ambientAudio;



    private IntPtr _windowHandle = IntPtr.Zero;

    private HwndSource? _hwndSource;



    private bool _isHovered = false;

    private bool _isTodoDrawerOpen = false;

    private bool _keepExpandedUntilInteraction = false;

    private bool _microCommitmentCompletedForSession = false;

    private bool _isSyncingVolumeSlider = false;

    private double _preDuckVolume = 0.5;

    private bool _isDucked = false;



    private HudDockAnchor? _dockAnchor = null;

    private bool _needsPostLoadLegacyAnchorSync = false;

    internal HudDockAnchor? CurrentDockAnchor => _dockAnchor;

    private bool _isWindowDragging = false;

    private bool _isInHostagePosition = false;

    private double _lastHostageScale = 1.0;

    private bool? _lastExpandCardState = null;

    private DispatcherTimer? _hoverLeaveTimer = null;

    private DispatcherTimer? _driftClickTimer = null;

    private bool _suppressDriftSingleClick = false;



    private int _topmostTickCounter = 0;

    private static readonly SolidColorBrush BrushMeltdownBorder = CreateFrozenBrush("#FFFF2A2A");



    public HudWindow(

        TimerEngine engine,

        StorageService storage,

        NotificationService notifications,

        Action openDashboardCallback,

        AmbientAudioService? ambientAudio = null)

    {

        InitializeComponent();

        this.Icon = IconHelper.GetWindowIconSource();

        _engine = engine;

        _storage = storage;

        _notifications = notifications;

        _openDashboardCallback = openDashboardCallback;

        _ambientAudio = ambientAudio ?? new AmbientAudioService(storage, engine);

        _ambientAudio.StatusChanged += () => Dispatcher.Invoke(UpdateAmbientButtonVisual);



        // Restore Position

        RestorePosition();



        // Bind Engine Events

        _engine.Tick += OnEngineTick;

        _engine.StateChanged += OnEngineStateChanged;
        _engine.FocusStarted += OnFocusStarted;

        _engine.BreakStarted += OnBreakStarted;

        _engine.BreakFinished += OnBreakFinished;

        _engine.FirstBloodUnlocked += OnFirstBloodUnlocked;

        _engine.NotificationRequested += OnNotificationRequested;



        TaskDrawer.TasksRendered += OnTaskRowsRendered;
        TaskDrawer.InteractionEnded += OnTaskInteractionEnded;
        TaskDrawer.AnimatedCollapse += AnimateTaskDrawerCollapse;
        ExamDrawers.SubtitleRequested += OnExamSubtitleRequested;
        ExamDrawers.AttentionRequested += OnExamAttentionRequested;
        ExamDrawers.AttentionReleased += OnExamAttentionReleased;
        ExamDrawers.TaskDrawerDismissRequested += () => TaskDrawer.Visibility = Visibility.Collapsed;
        ExamDrawers.AppearanceChanged += () => SyncVisibilityAndOpacity();
        ExamDrawers.HazardChanged += PaintExamHazard;
        ExamDrawers.Connect(storage, engine, notifications);
        TaskDrawer.Connect(storage, engine);

        UpdateUiState();

        UpdateVaultDisplay();

        UpdateDriftDisplay();

        SyncVisibilityAndOpacity(animate: false);



        this.Loaded += (s, e) =>

        {

            EnsureTopmost();

            if (!_isInHostagePosition && !IsOffscreenForHeadlessRender())

            {

                if (_needsPostLoadLegacyAnchorSync)

                {

                    _needsPostLoadLegacyAnchorSync = false;

                    var workArea = GetCurrentMonitorWorkAreaStruct();

                    double height = this.ActualHeight > 50.0 ? this.ActualHeight : EstimatedExpandedWindowHeight;

                    _dockAnchor = HudDockingCalculator.InferAnchorFromWindowBounds(

                        this.Left, this.Top, CurrentExpandedWindowWidth, height, HudMargins, workArea, _dockAnchor?.AnchorX);

                }

                ApplyAnchorPosition(clampToWorkArea: true);

            }

            ExamDrawers.RefreshQueue();

        };

        this.Activated += (s, e) => EnsureTopmost();

        this.Deactivated += (s, e) => EnsureTopmost();

        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;



        this.Closed += (s, e) => Cleanup();




    }



    private bool IsOffscreenForHeadlessRender() =>
        this.Left <= -10000.0 || this.Top <= -10000.0;

    private HudWorkArea GetCurrentMonitorWorkAreaStruct()
    {
        var (left, top, width, height) = GetCurrentMonitorWorkArea();
        return new HudWorkArea(left, top, width, height);
    }

    private (double left, double top, double width, double height) GetCurrentMonitorWorkArea()

    {

        try

        {

            if (_windowHandle != IntPtr.Zero)

            {

                IntPtr hMonitor = MonitorFromWindow(_windowHandle, MONITOR_DEFAULTTONEAREST);

                if (hMonitor != IntPtr.Zero)

                {

                    var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };

                    if (GetMonitorInfo(hMonitor, ref mi))

                    {

                        var dpi = VisualTreeHelper.GetDpi(this);

                        double scaleX = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;

                        double scaleY = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0;

                        double l = mi.rcWork.Left / scaleX;

                        double t = mi.rcWork.Top / scaleY;

                        double r = mi.rcWork.Right / scaleX;

                        double b = mi.rcWork.Bottom / scaleY;

                        return (l, t, Math.Max(400.0, r - l), Math.Max(300.0, b - t));

                    }

                }

            }

        }

        catch { }



        var work = SystemParameters.WorkArea;
        if (work.Width >= 400.0 && work.Height >= 300.0)
        {
            return (work.Left, work.Top, work.Width, work.Height);
        }

        return (0.0, 0.0, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight);

    }



    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)

    {

        base.OnRenderSizeChanged(sizeInfo);

        if (_isInHostagePosition && _engine.IsHostageModeActive)

        {

            CenterWindowForHostageMode(_lastHostageScale);

        }

        else if (!_isWindowDragging && !IsOffscreenForHeadlessRender() && (sizeInfo.HeightChanged || sizeInfo.WidthChanged))

        {

            ApplyAnchorPosition(clampToWorkArea: true);

        }

    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        if (_isInHostagePosition && _engine.IsHostageModeActive)
        {
            CenterWindowForHostageMode(_lastHostageScale);
        }
        else if (!_isWindowDragging && !IsOffscreenForHeadlessRender() && this.IsLoaded)
        {
            ApplyAnchorPosition(clampToWorkArea: true);
        }
    }



    private void CenterWindowForHostageMode(double scale)

    {

        var (monLeft, monTop, monWidth, monHeight) = GetCurrentMonitorWorkArea();

        double winW = this.ActualWidth > 50 ? this.ActualWidth : (ExpandedWindowWidth * scale);

        double winH = this.ActualHeight > 50 ? this.ActualHeight : (220.0 * scale);

        this.Left = monLeft + (monWidth - winW) / 2.0;

        this.Top = monTop + (monHeight - winH) / 2.0;

    }



    private double UserHudScale => Math.Clamp(_storage.Settings.FontSizeScale, 0.75, 1.25);
    private double CurrentExpandedWindowWidth => (ExpandedCardWidth * UserHudScale) + OuterHorizontalMargin;
    private double CurrentExpandedHalfWidth => CurrentExpandedWindowWidth / 2.0;

    private void ApplyUserHudScale()
    {
        if (_isInHostagePosition) return;
        double scale = UserHudScale;
        bool changed = false;
        if (Math.Abs(HostageLayoutScale.ScaleX - scale) > 0.005)
        {
            HostageLayoutScale.ScaleX = scale;
            HostageLayoutScale.ScaleY = scale;
            changed = true;
        }
        double targetWidth = CurrentExpandedWindowWidth;
        if (Math.Abs(this.Width - targetWidth) > 0.5)
        {
            this.Width = targetWidth;
            changed = true;
        }
        if (changed && this.IsLoaded && !IsOffscreenForHeadlessRender())
        {
            ApplyAnchorPosition(clampToWorkArea: true);
        }
    }

    private void SyncHostagePositionAndScale()

    {

        bool hostage = _engine.IsHostageModeActive;

        if (hostage)

        {

            if (this.IsLoaded && !this.IsVisible)

            {

                this.Show();

            }



            double scale = UserHudScale * _engine.GetHostageScaleMultiplier();

            if (!_isInHostagePosition || Math.Abs(scale - _lastHostageScale) > 0.01)

            {

                _isInHostagePosition = true;

                _lastHostageScale = scale;

                HostageLayoutScale.ScaleX = scale;

                HostageLayoutScale.ScaleY = scale;

                this.Width = (ExpandedCardWidth * scale) + OuterHorizontalMargin;

                HudCardHost.HorizontalAlignment = HorizontalAlignment.Center;

                HudCardHost.RenderTransformOrigin = new System.Windows.Point(0.5, 0.5);

                CenterWindowForHostageMode(scale);

                UpdateLockIcon();

            }

        }

        else if (_isInHostagePosition)

        {

            _isInHostagePosition = false;

            _lastHostageScale = 1.0;

            ApplyUserHudScale();

            RestorePosition();

        }

        else
        {
            ApplyUserHudScale();
        }

    }



    private HudDockAnchor GetEffectiveDockAnchor()
    {
        if (_isInHostagePosition)
        {
            var workArea = GetCurrentMonitorWorkAreaStruct();
            return new HudDockAnchor(
                HudHorizontalAnchor.Center,
                HudVerticalAnchor.Middle,
                workArea.Left + (workArea.Width / 2.0),
                workArea.Top + (workArea.Height / 2.0));
        }

        if (_dockAnchor.HasValue)
        {
            return _dockAnchor.Value;
        }

        var currentWork = GetCurrentMonitorWorkAreaStruct();
        double height = this.ActualHeight > 50.0 ? this.ActualHeight : EstimatedExpandedWindowHeight;
        return HudDockingCalculator.InferAnchorFromWindowBounds(
            this.Left, this.Top, CurrentExpandedWindowWidth, height, HudMargins, currentWork);
    }

    private void UpdateAnchorAlignmentAndOrigin()
    {
        if (_isInHostagePosition)
        {
            HudCardHost.HorizontalAlignment = HorizontalAlignment.Center;
            HudCardHost.RenderTransformOrigin = new System.Windows.Point(0.5, 0.5);
            return;
        }

        var anchor = GetEffectiveDockAnchor();
        HudCardHost.HorizontalAlignment = anchor.Horizontal switch
        {
            HudHorizontalAnchor.Left => HorizontalAlignment.Left,
            HudHorizontalAnchor.Right => HorizontalAlignment.Right,
            _ => HorizontalAlignment.Center
        };

        var (originX, originY) = HudDockingCalculator.GetRenderTransformOrigin(anchor.Horizontal, anchor.Vertical);
        HudCardHost.RenderTransformOrigin = new System.Windows.Point(originX, originY);
    }

    private void ApplyAnchorPosition(bool clampToWorkArea = true)
    {
        if (_isInHostagePosition || !_dockAnchor.HasValue || IsOffscreenForHeadlessRender())
        {
            return;
        }

        var workArea = GetCurrentMonitorWorkAreaStruct();
        double windowHeight = this.ActualHeight > 50.0 ? this.ActualHeight : EstimatedExpandedWindowHeight;

        var (targetLeft, targetTop) = HudDockingCalculator.ComputePositionForSize(
            _dockAnchor.Value,
            CurrentExpandedWindowWidth,
            windowHeight,
            HudMargins,
            workArea,
            clampToWorkArea);

        if (Math.Abs(this.Left - targetLeft) > 0.5)
        {
            this.Left = targetLeft;
        }

        if (Math.Abs(this.Top - targetTop) > 0.5)
        {
            this.Top = targetTop;
        }

        UpdateAnchorAlignmentAndOrigin();
    }



    public bool IsMainHotkeyRegistered { get; private set; } = true;
    public bool IsPauseHotkeyRegistered { get; private set; } = true;
    public bool IsTodosHotkeyRegistered { get; private set; } = true;
    public bool IsCompleteTopHotkeyRegistered { get; private set; } = true;

    public void RegisterConfiguredHotkeys()
    {
        if (_windowHandle == IntPtr.Zero) return;

        try
        {
            UnregisterHotKey(_windowHandle, HOTKEY_ID_MAIN);
            UnregisterHotKey(_windowHandle, HOTKEY_ID_TODOS);
            UnregisterHotKey(_windowHandle, HOTKEY_ID_COMPLETE_TOP);
            UnregisterHotKey(_windowHandle, HOTKEY_ID_PAUSE);

            IsMainHotkeyRegistered = TryRegisterSingleHotkey(HOTKEY_ID_MAIN, _storage.Settings.HotkeyMain, "Alt+X");
            IsTodosHotkeyRegistered = TryRegisterSingleHotkey(HOTKEY_ID_TODOS, _storage.Settings.HotkeyToggleTasks, "Ctrl+Alt+T");
            IsCompleteTopHotkeyRegistered = TryRegisterSingleHotkey(HOTKEY_ID_COMPLETE_TOP, _storage.Settings.HotkeyCompleteTopTask, "Ctrl+Alt+D");
            IsPauseHotkeyRegistered = TryRegisterSingleHotkey(HOTKEY_ID_PAUSE, _storage.Settings.HotkeyPause, "Ctrl+Alt+P");
        }
        catch { }

        SyncHotkeyLabels();
    }

    private bool TryRegisterSingleHotkey(int id, string? configured, string fallback)
    {
        string candidate = string.IsNullOrWhiteSpace(configured) ? fallback : configured;
        if (!HotkeyParser.TryParse(candidate, out var parsed) && !HotkeyParser.TryParse(fallback, out parsed))
            return false;

        return RegisterHotKey(_windowHandle, id, parsed.Modifiers, parsed.VirtualKey);
    }

    public bool TryRebindHotkey(string actionTag, string normalizedShortcut, out string? errorMessage)
    {
        errorMessage = null;
        if (!HotkeyParser.TryParse(normalizedShortcut, out var parsed))
        {
            errorMessage = "Invalid shortcut combination";
            return false;
        }

        string currentMain = string.IsNullOrWhiteSpace(_storage.Settings.HotkeyMain) ? "Alt+X" : _storage.Settings.HotkeyMain;
        string currentPause = string.IsNullOrWhiteSpace(_storage.Settings.HotkeyPause) ? "Ctrl+Alt+P" : _storage.Settings.HotkeyPause;
        string currentTasks = string.IsNullOrWhiteSpace(_storage.Settings.HotkeyToggleTasks) ? "Ctrl+Alt+T" : _storage.Settings.HotkeyToggleTasks;
        string currentComplete = string.IsNullOrWhiteSpace(_storage.Settings.HotkeyCompleteTopTask) ? "Ctrl+Alt+D" : _storage.Settings.HotkeyCompleteTopTask;

        var otherShortcuts = new (string Tag, string Value)[]
        {
            ("Main", currentMain),
            ("Pause", currentPause),
            ("Tasks", currentTasks),
            ("CompleteTop", currentComplete)
        };

        foreach (var (otherTag, otherValue) in otherShortcuts)
        {
            if (otherTag != actionTag && string.Equals(otherValue, parsed.Normalized, StringComparison.OrdinalIgnoreCase))
            {
                errorMessage = $"{parsed.Normalized} is already assigned to another Flowmodoro action";
                return false;
            }
        }

        (int hotkeyId, string previousShortcut, string fallback) = actionTag switch
        {
            "Main" => (HOTKEY_ID_MAIN, currentMain, "Alt+X"),
            "Pause" => (HOTKEY_ID_PAUSE, currentPause, "Ctrl+Alt+P"),
            "Tasks" => (HOTKEY_ID_TODOS, currentTasks, "Ctrl+Alt+T"),
            "CompleteTop" => (HOTKEY_ID_COMPLETE_TOP, currentComplete, "Ctrl+Alt+D"),
            _ => (0, "", "")
        };

        if (hotkeyId == 0)
        {
            errorMessage = "Unknown shortcut action";
            return false;
        }

        if (_windowHandle != IntPtr.Zero)
        {
            try
            {
                UnregisterHotKey(_windowHandle, hotkeyId);
                bool registered = RegisterHotKey(_windowHandle, hotkeyId, parsed.Modifiers, parsed.VirtualKey);
                if (!registered)
                {
                    // Restore previous working binding so user never loses a working shortcut
                    bool restored = TryRegisterSingleHotkey(hotkeyId, previousShortcut, fallback);
                    SetHotkeyRegisteredFlag(actionTag, restored);
                    errorMessage = $"{parsed.Normalized} is reserved or in use — kept {previousShortcut}";
                    return false;
                }
            }
            catch
            {
                bool restored = TryRegisterSingleHotkey(hotkeyId, previousShortcut, fallback);
                SetHotkeyRegisteredFlag(actionTag, restored);
                errorMessage = $"Could not register {parsed.Normalized} — kept {previousShortcut}";
                return false;
            }
        }

        switch (actionTag)
        {
            case "Main": _storage.Settings.HotkeyMain = parsed.Normalized; break;
            case "Pause": _storage.Settings.HotkeyPause = parsed.Normalized; break;
            case "Tasks": _storage.Settings.HotkeyToggleTasks = parsed.Normalized; break;
            case "CompleteTop": _storage.Settings.HotkeyCompleteTopTask = parsed.Normalized; break;
        }

        SetHotkeyRegisteredFlag(actionTag, true);
        _storage.SaveSettings();
        SyncHotkeyLabels();
        return true;
    }

    private void SetHotkeyRegisteredFlag(string actionTag, bool registered)
    {
        switch (actionTag)
        {
            case "Main": IsMainHotkeyRegistered = registered; break;
            case "Pause": IsPauseHotkeyRegistered = registered; break;
            case "Tasks": IsTodosHotkeyRegistered = registered; break;
            case "CompleteTop": IsCompleteTopHotkeyRegistered = registered; break;
        }
    }

    private void SyncHotkeyLabels()
    {
        string mainShortcut = string.IsNullOrWhiteSpace(_storage.Settings.HotkeyMain)
            ? "Alt+X"
            : _storage.Settings.HotkeyMain;
        if (TxtBtnMainHotkeyHint != null)
        {
            TxtBtnMainHotkeyHint.Text = mainShortcut;
        }
    }

    protected override void OnSourceInitialized(EventArgs e)

    {

        base.OnSourceInitialized(e);



        try

        {

            _windowHandle = new WindowInteropHelper(this).Handle;

            if (_windowHandle != IntPtr.Zero)

            {

                EnsureTopmost();

                _hwndSource = HwndSource.FromHwnd(_windowHandle);

                _hwndSource?.AddHook(HwndHook);

                RegisterConfiguredHotkeys();

            }

        }

        catch { }

    }



    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        Dispatcher.InvokeAsync(() =>
        {
            EnsureTopmost();
            if (_isInHostagePosition && _engine.IsHostageModeActive)
            {
                CenterWindowForHostageMode(_lastHostageScale);
            }
            else if (!IsOffscreenForHeadlessRender())
            {
                ApplyAnchorPosition(clampToWorkArea: true);
            }
        });
    }



    public void EnsureTopmost()

    {

        try

        {

            if (!this.Topmost)

            {

                this.Topmost = true;

            }



            if (_windowHandle != IntPtr.Zero)

            {

                SetWindowPos(_windowHandle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER);

            }

        }

        catch { }

    }



    public void Cleanup()

    {

        try

        {

            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
            TaskDrawer.Disconnect();
            ExamDrawers.Disconnect();
            if (_windowHandle != IntPtr.Zero)

            {

                UnregisterHotKey(_windowHandle, HOTKEY_ID_MAIN);

                UnregisterHotKey(_windowHandle, HOTKEY_ID_TODOS);

                UnregisterHotKey(_windowHandle, HOTKEY_ID_COMPLETE_TOP);

                UnregisterHotKey(_windowHandle, HOTKEY_ID_PAUSE);

                _windowHandle = IntPtr.Zero;

            }

            if (_hwndSource != null)

            {

                _hwndSource.RemoveHook(HwndHook);

                _hwndSource = null;

            }



            try

            {

                _ambientAudio.Dispose();

            }

            catch { }

        }

        catch { }

    }



    private IntPtr HwndHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)

    {

        if (msg == WM_HOTKEY)

        {

            int hotkeyId = wParam.ToInt32();

            if (hotkeyId == HOTKEY_ID_MAIN)

            {

                handled = true;

                ExecuteMainAction();

            }

            else if (hotkeyId == HOTKEY_ID_TODOS)

            {

                handled = true;

                ToggleTodoDrawerViaHotkey();

            }

            else if (hotkeyId == HOTKEY_ID_COMPLETE_TOP)

            {

                handled = true;

                CompleteTopTaskViaHotkey();

            }

            else if (hotkeyId == HOTKEY_ID_PAUSE)

            {

                handled = true;

                _engine.TogglePauseFocus();

            }

        }

        return IntPtr.Zero;

    }



    private void ToggleTodoDrawerViaHotkey()

    {

        if (!IsVisible) Show();



        bool isDrawerCurrentlyVisible = _isTodoDrawerOpen &&

                                        TaskDrawer.Visibility == Visibility.Visible &&

                                        TaskDrawer.Opacity > 0.1;



        if (!isDrawerCurrentlyVisible)

        {

            _isTodoDrawerOpen = true;

            _keepExpandedUntilInteraction = true;

            UpdateTodoButtonAppearance();

            ApplyOpacity(_storage.Settings.HoverOpacity);

            AnimateHoverState(showTopBar: true, showActionBar: true);

            TaskDrawer.SetOpen(true);

        }

        else

        {

            _isTodoDrawerOpen = false;

            _keepExpandedUntilInteraction = false;

            UpdateTodoButtonAppearance();

            TaskDrawer.SetOpen(false);

            SyncVisibilityAndOpacity();

        }

    }



    private void CompleteTopTaskViaHotkey()

    {

        var topTask = _storage.GetTodayTodos().FirstOrDefault(t => !t.IsCompleted);

        if (topTask != null)

        {

            HabitsTodosCoordinator.ToggleTodo(_storage, topTask.Id);

            _notifications.Notify("Task Completed ✓", topTask.Text);

        }

    }



    public void ApplyStartupMomentum()

    {

        if (_storage.Settings.AutoUnrollTasks && _storage.GetTodayTodos().Count > 0)

        {

            _isTodoDrawerOpen = true;

            _keepExpandedUntilInteraction = true;

        }



        if (_storage.Settings.NonNeutralModeEnabled)

        {

            _engine.EnforceNonNeutralMode();

        }



        UpdateTodoButtonAppearance();

        TaskDrawer.RequestRefresh();

        SyncVisibilityAndOpacity();

    }



    private bool ShouldForceFirstBloodAlert =>

        !_engine.IsFirstBloodUnlocked &&

        _engine.CurrentState != TimerState.Focus &&

        _engine.CurrentState != TimerState.Paused &&

        _engine.CurrentState != TimerState.Break;



    private bool ShouldShowActionBar =>

        _isHovered ||

        TaskDrawer.IsDragging ||

        TaskDrawer.IsEditingText ||

        _keepExpandedUntilInteraction ||

        _engine.IsHostageModeActive ||

        _engine.CurrentState == TimerState.Paused ||

        _engine.CurrentState == TimerState.Drift;



    private bool ShouldForceAwake =>

        ShouldShowActionBar ||

        ShouldForceFirstBloodAlert ||

        _storage.Data.IsReactorMeltdownActive ||

        (_storage.Data.MeltdownGraceExpiryUtc.HasValue && DateTime.UtcNow < _storage.Data.MeltdownGraceExpiryUtc.Value) ||

        ExamDrawers.HasPendingDebrief;



    private void SyncVisibilityAndOpacity(bool animate = true)

    {

        bool showTopBar = ShouldForceAwake || !_storage.Settings.GhostModeEnabled;

        bool showActionBar = ShouldShowActionBar || !_storage.Settings.GhostModeEnabled;



        double targetOpacity = (ShouldForceAwake || !_storage.Settings.GhostModeEnabled)

            ? _storage.Settings.HoverOpacity

            : _storage.Settings.IdleOpacity;



        ApplyOpacity(targetOpacity, animate ? 0.16 : 0.0);

        AnimateHoverState(showTopBar, showActionBar, animate);

        SyncHostagePositionAndScale();

        ExamDrawers.RefreshHazard();

    }



    private void RestorePosition()
    {
        var settings = _storage.Settings;

        if (settings.WindowLeft.HasValue && settings.WindowTop.HasValue)
        {
            double left = settings.WindowLeft.Value;
            double top = settings.WindowTop.Value;

            if (left >= SystemParameters.VirtualScreenLeft - HudMargins.Left - 100 &&
                left < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 60 &&
                top >= SystemParameters.VirtualScreenTop - HudMargins.Top - 40 &&
                top < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 40)
            {
                double anchorX = (settings.WindowCenterX.HasValue &&
                    settings.WindowCenterX.Value >= SystemParameters.VirtualScreenLeft &&
                    settings.WindowCenterX.Value <= SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth)
                    ? settings.WindowCenterX.Value
                    : left + CurrentExpandedHalfWidth;

                this.Left = anchorX - CurrentExpandedHalfWidth;
                this.Top = top;

                var workArea = GetCurrentMonitorWorkAreaStruct();
                double windowHeight = this.ActualHeight > 50.0 ? this.ActualHeight : EstimatedExpandedWindowHeight;

                if (Enum.TryParse<HudHorizontalAnchor>(settings.WindowHorizontalAnchor, ignoreCase: true, out var savedH) &&
                    Enum.TryParse<HudVerticalAnchor>(settings.WindowVerticalAnchor, ignoreCase: true, out var savedV) &&
                    settings.WindowAnchorY.HasValue)
                {
                    _dockAnchor = new HudDockAnchor(savedH, savedV, anchorX, settings.WindowAnchorY.Value);
                    _needsPostLoadLegacyAnchorSync = false;
                }
                else
                {
                    _dockAnchor = HudDockingCalculator.InferAnchorFromWindowBounds(
                        this.Left, this.Top, CurrentExpandedWindowWidth, windowHeight, HudMargins, workArea, anchorX);
                    _needsPostLoadLegacyAnchorSync = !this.IsLoaded;
                }

                if (this.IsLoaded && !IsOffscreenForHeadlessRender())
                {
                    ApplyAnchorPosition(clampToWorkArea: true);
                }
                else
                {
                    UpdateAnchorAlignmentAndOrigin();
                }
            }
            else
            {
                SetDefaultPosition();
            }
        }
        else
        {
            SetDefaultPosition();
        }

        UpdateLockIcon();
    }

    public void ResetToTopCenter()
    {
        SetDefaultPosition();
        SavePosition();
    }

    private void SetDefaultPosition()
    {
        var workArea = GetCurrentMonitorWorkAreaStruct();
        double centerX = workArea.Left + (workArea.Width / 2.0);
        this.Left = centerX - CurrentExpandedHalfWidth;
        this.Top = workArea.Top + 30.0;
        _dockAnchor = new HudDockAnchor(
            HudHorizontalAnchor.Center,
            HudVerticalAnchor.Top,
            centerX,
            this.Top + HudMargins.Top);
        _needsPostLoadLegacyAnchorSync = false;
        UpdateAnchorAlignmentAndOrigin();
    }

    private void SavePosition()
    {
        if (_isInHostagePosition) return;
        var anchor = GetEffectiveDockAnchor();
        _storage.Settings.WindowLeft = this.Left;
        _storage.Settings.WindowTop = this.Top;
        _storage.Settings.WindowCenterX = anchor.AnchorX;
        _storage.Settings.WindowAnchorY = anchor.AnchorY;
        _storage.Settings.WindowHorizontalAnchor = anchor.Horizontal.ToString();
        _storage.Settings.WindowVerticalAnchor = anchor.Vertical.ToString();
        _storage.SaveSettings();
    }



    private void SetTimerDisplayText(string formattedTime)

    {

        if (string.IsNullOrEmpty(formattedTime))

        {

            TimerRunLead.Text = "00";

            TimerRunColon1.Text = ":";

            TimerRunMid.Text = "00";

            TimerRunColon2.Text = string.Empty;

            TimerRunTail.Text = string.Empty;

            return;

        }



        // True typographical minus (U+2212) for Fraunces lining balance

        if (formattedTime.StartsWith('-'))

        {

            formattedTime = "−" + formattedTime.Substring(1);

        }



        string[] parts = formattedTime.Split(':');

        if (parts.Length == 2)

        {

            TimerRunLead.Text = parts[0];

            TimerRunColon1.Text = ":";

            TimerRunMid.Text = parts[1];

            TimerRunColon2.Text = string.Empty;

            TimerRunTail.Text = string.Empty;

        }

        else if (parts.Length == 3)

        {

            TimerRunLead.Text = parts[0];

            TimerRunColon1.Text = ":";

            TimerRunMid.Text = parts[1];

            TimerRunColon2.Text = ":";

            TimerRunTail.Text = parts[2];

        }

        else

        {

            TimerRunLead.Text = formattedTime;

            TimerRunColon1.Text = string.Empty;

            TimerRunMid.Text = string.Empty;

            TimerRunColon2.Text = string.Empty;

            TimerRunTail.Text = string.Empty;

        }

    }



    private void UpdateTimerSubtitle()

    {

        if (!string.IsNullOrEmpty(_storage.Data.ActiveScheduledTestId))

        {

            var activeTest = _storage.GetScheduledTests().Find(t => t.Id == _storage.Data.ActiveScheduledTestId);

            if (activeTest != null)

            {

                TxtTimerSubtitle.Text = $"⚔️ EXAM IN PROGRESS · {activeTest.Title.ToUpper()}";

                return;

            }

        }



        if (_storage.Data.IsReactorMeltdownActive)

        {

            TxtTimerSubtitle.Text = "SYSTEM OVERLOAD · TEST ABANDONED";

            return;

        }



        if (_storage.Data.MeltdownGraceExpiryUtc.HasValue && DateTime.UtcNow < _storage.Data.MeltdownGraceExpiryUtc.Value)

        {

            long remainingGraceSecs = (long)(_storage.Data.MeltdownGraceExpiryUtc.Value - DateTime.UtcNow).TotalSeconds;

            TxtTimerSubtitle.Text = $"BREACH IMMINENT · RE-IGNITE IN {remainingGraceSecs / 60:D2}:{remainingGraceSecs % 60:D2}";

            return;

        }



        string todayKey = StorageService.GetStudyDateKey();

        double ratio = _storage.Settings.FocusToBreakRatio > 0 ? _storage.Settings.FocusToBreakRatio : 5.0;



        switch (_engine.CurrentState)

        {

            case TimerState.Focus:

                int completedSessionsToday = _storage.Data.Sessions.Count(s =>

                    s.FocusDurationMs > 0 &&

                    StorageService.GetSessionStudyDateKey(s) == todayKey);

                int currentSessionNum = completedSessionsToday + 1;

                int earnedBreakMins = (int)(_engine.GetCurrentFocusMs() / ratio / 60000.0);

                TxtTimerSubtitle.Text = $"SESSION {currentSessionNum} · EARNING {earnedBreakMins}M BREAK";

                break;



            case TimerState.Paused:

                int pausedBreakMins = (int)(_engine.GetCurrentFocusMs() / ratio / 60000.0);

                TxtTimerSubtitle.Text = $"PAUSED · {pausedBreakMins}M BREAK ACCRUED";

                break;



            case TimerState.Break:

                TxtTimerSubtitle.Text = "EARNED PAUSE · REMAINING";

                break;



            case TimerState.Drift:

                TxtTimerSubtitle.Text = "OVERTIME DRIFT · IGNITE FLOW TO SETTLE";

                break;



            case TimerState.Idle:

            default:

                TxtTimerSubtitle.Text = _engine.IsHostageModeActive

                    ? "CENTER LOCKED · IGNITE FLOW TO RELEASE"

                    : $"READY · {ratio:0.#}:1 FLOW RATIO";

                break;

        }

    }



    private void OnEngineTick()

    {

        Dispatcher.Invoke(() =>

        {

            if (++_topmostTickCounter % 4 == 0)

            {

                EnsureTopmost();

            }



            SetTimerDisplayText(_engine.GetFormattedDisplayTime());

            UpdateTimerSubtitle();



            if (_engine.CurrentState == TimerState.Drift)

            {

                UpdateDriftDisplay();

            }



            if (ShouldForceFirstBloodAlert)

            {

                UpdateTopBarCenterText();

            }



            if (_engine.IsHostageModeActive || _isInHostagePosition)

            {

                SyncVisibilityAndOpacity();

            }



            UpdateMicroCommitmentBar();

        });

    }



    private void OnEngineStateChanged()

    {

        Dispatcher.Invoke(() =>

        {

            EnsureTopmost();



            if (_engine.CurrentState == TimerState.Focus)

            {

                _keepExpandedUntilInteraction = false;

            }



            UpdateUiState();

            UpdateVaultDisplay();

            UpdateDriftDisplay();

            SyncVisibilityAndOpacity();

        });

    }



    private void OnFocusStarted()
    {
        Dispatcher.Invoke(() =>
        {
            _microCommitmentCompletedForSession = false;
            MicroCommitmentBar.BeginAnimation(Border.OpacityProperty, null);
            MicroCommitmentBar.Opacity = 1.0;
            MicroCommitmentBar.Background = BrushMicroGradient;
            MicroCommitmentBar.Width = 0;

            GhostProgressTrack.BeginAnimation(UIElement.OpacityProperty, null);
            GhostProgressArc.BeginAnimation(UIElement.OpacityProperty, null);
            GhostProgressTrack.Opacity = 1.0;
            GhostProgressArc.Opacity = 1.0;

            UpdateMicroCommitmentBar();
            _notifications.PlayFocusStart();
        });
    }



    private void OnBreakStarted()

    {

        Dispatcher.Invoke(() =>

        {

            _notifications.PlayBreakStart();

        });

    }



    private void OnBreakFinished()

    {

        Dispatcher.Invoke(() =>

        {

            _notifications.PlayOvertimeAlert();

        });

    }



    private void OnFirstBloodUnlocked()

    {

        Dispatcher.Invoke(() =>

        {

            UpdateUiState();

            UpdateVaultDisplay();

            UpdateTopBarCenterText();

            SyncVisibilityAndOpacity();

        });

    }



    private void OnNotificationRequested(string title, string message)

    {

        Dispatcher.Invoke(() =>

        {

            _notifications.Notify(title, message);

        });

    }



    private bool IsCompactGhostPill => _lastExpandCardState == false;

    private static readonly Geometry FullGhostProgressCircle = CreateFrozenCircleGeometry(10.0, 10.0, 8.0);

    private static Geometry CreateFrozenCircleGeometry(double cx, double cy, double radius)
    {
        var geom = new EllipseGeometry(new System.Windows.Point(cx, cy), radius, radius);
        geom.Freeze();
        return geom;
    }

    internal static Geometry? BuildGhostProgressGeometry(double progress, double center = 10.0, double radius = 8.0)
    {
        double clamped = Math.Clamp(progress, 0.0, 1.0);
        if (clamped <= 0.001)
        {
            return null;
        }
        if (clamped >= 0.999)
        {
            return Math.Abs(center - 10.0) < 0.01 && Math.Abs(radius - 8.0) < 0.01
                ? FullGhostProgressCircle
                : CreateFrozenCircleGeometry(center, center, radius);
        }

        double angleRad = (clamped * 2.0 * Math.PI) - (Math.PI / 2.0);
        double endX = center + (radius * Math.Cos(angleRad));
        double endY = center + (radius * Math.Sin(angleRad));
        bool isLargeArc = clamped > 0.5;

        var geom = new StreamGeometry();
        using (var ctx = geom.Open())
        {
            ctx.BeginFigure(new System.Windows.Point(center, center - radius), isFilled: false, isClosed: false);
            ctx.ArcTo(
                new System.Windows.Point(endX, endY),
                new System.Windows.Size(radius, radius),
                rotationAngle: 0.0,
                isLargeArc: isLargeArc,
                sweepDirection: SweepDirection.Clockwise,
                isStroked: true,
                isSmoothJoin: false);
        }
        geom.Freeze();
        return geom;
    }

    private void SetGhostProgressRing(bool visible, double progress, SolidColorBrush stroke)
    {
        if (!visible)
        {
            GhostProgressTrack.BeginAnimation(UIElement.OpacityProperty, null);
            GhostProgressArc.BeginAnimation(UIElement.OpacityProperty, null);
            GhostProgressTrack.Visibility = Visibility.Collapsed;
            GhostProgressArc.Visibility = Visibility.Collapsed;
            GhostProgressArc.Data = null;
            return;
        }

        GhostProgressTrack.BeginAnimation(UIElement.OpacityProperty, null);
        GhostProgressArc.BeginAnimation(UIElement.OpacityProperty, null);
        GhostProgressTrack.Opacity = 1.0;
        GhostProgressArc.Opacity = 1.0;
        GhostProgressTrack.Visibility = Visibility.Visible;
        GhostProgressArc.Stroke = stroke;

        var geom = BuildGhostProgressGeometry(progress);
        GhostProgressArc.Data = geom;
        GhostProgressArc.Visibility = geom != null ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateMicroCommitmentBar()
    {
        if (_engine.CurrentState == TimerState.Break)
        {
            double breakProgress = Math.Clamp(_engine.GetBreakProgress(), 0.0, 1.0);
            if (IsCompactGhostPill)
            {
                MicroCommitmentTrack.Visibility = Visibility.Collapsed;
                MicroCommitmentBar.Width = 0;
                SetGhostProgressRing(visible: true, progress: breakProgress, stroke: BrushBreakDot);
                return;
            }

            SetGhostProgressRing(visible: false, progress: 0.0, stroke: BrushBreakDot);
            if (MicroCommitmentTrack.Visibility != Visibility.Visible)
            {
                MicroCommitmentTrack.Visibility = Visibility.Visible;
            }
            MicroCommitmentBar.BeginAnimation(Border.OpacityProperty, null);
            MicroCommitmentBar.Opacity = 1.0;
            MicroCommitmentBar.Background = BrushBreakDot;

            double breakTrackWidth = MicroCommitmentTrack.ActualWidth > 0
                ? MicroCommitmentTrack.ActualWidth
                : Math.Max(80, ExpandedCardWidth - 40);
            MicroCommitmentBar.Width = breakTrackWidth * breakProgress;
            return;
        }

        if ((_engine.CurrentState != TimerState.Focus && _engine.CurrentState != TimerState.Paused) ||
            !_storage.Settings.MicroCommitmentBarEnabled)
        {
            if (MicroCommitmentTrack.Visibility != Visibility.Collapsed)
            {
                MicroCommitmentTrack.Visibility = Visibility.Collapsed;
            }
            MicroCommitmentBar.Width = 0;
            SetGhostProgressRing(visible: false, progress: 0.0, stroke: BrushFlowDot);
            return;
        }

        if (_microCommitmentCompletedForSession)
        {
            if (IsCompactGhostPill)
            {
                MicroCommitmentTrack.Visibility = Visibility.Collapsed;
                MicroCommitmentBar.Width = 0;
            }
            else
            {
                SetGhostProgressRing(visible: false, progress: 0.0, stroke: BrushFlowDot);
            }
            return;
        }

        double progress = Math.Clamp(_engine.GetMicroCommitmentProgress(), 0.0, 1.0);

        if (IsCompactGhostPill)
        {
            MicroCommitmentTrack.Visibility = Visibility.Collapsed;
            MicroCommitmentBar.Width = 0;
            SetGhostProgressRing(visible: true, progress: progress, stroke: BrushFlowDot);

            if (progress >= 1.0)
            {
                _microCommitmentCompletedForSession = true;
                var ringFadeOut = new DoubleAnimation
                {
                    From = 1.0,
                    To = 0.0,
                    BeginTime = TimeSpan.FromMilliseconds(350),
                    Duration = TimeSpan.FromMilliseconds(650),
                    EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
                };
                ringFadeOut.Completed += (s, e) =>
                {
                    if (_microCommitmentCompletedForSession || (_engine.CurrentState != TimerState.Focus && _engine.CurrentState != TimerState.Paused))
                    {
                        SetGhostProgressRing(visible: false, progress: 0.0, stroke: BrushFlowDot);
                    }
                };
                GhostProgressTrack.BeginAnimation(UIElement.OpacityProperty, ringFadeOut);
                GhostProgressArc.BeginAnimation(UIElement.OpacityProperty, ringFadeOut);
            }
            return;
        }

        SetGhostProgressRing(visible: false, progress: 0.0, stroke: BrushFlowDot);

        if (MicroCommitmentTrack.Visibility != Visibility.Visible)
        {
            MicroCommitmentTrack.Visibility = Visibility.Visible;
        }

        double trackWidth = MicroCommitmentTrack.ActualWidth > 0
            ? MicroCommitmentTrack.ActualWidth
            : Math.Max(80, ExpandedCardWidth - 40);

        MicroCommitmentBar.BeginAnimation(Border.OpacityProperty, null);
        MicroCommitmentBar.Opacity = 1.0;
        MicroCommitmentBar.Background = progress >= 1.0 ? BrushFlowDot : BrushMicroGradient;
        MicroCommitmentBar.Width = trackWidth * progress;

        if (progress >= 1.0)
        {
            _microCommitmentCompletedForSession = true;
            MicroCommitmentBar.Background = BrushFlowDot;

            var fadeOut = new DoubleAnimation
            {
                From = 1.0,
                To = 0.0,
                BeginTime = TimeSpan.FromMilliseconds(350),
                Duration = TimeSpan.FromMilliseconds(650),
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            };
            fadeOut.Completed += (s, e) =>
            {
                if (_microCommitmentCompletedForSession || (_engine.CurrentState != TimerState.Focus && _engine.CurrentState != TimerState.Paused))
                {
                    MicroCommitmentTrack.Visibility = Visibility.Collapsed;
                }
            };
            MicroCommitmentBar.BeginAnimation(Border.OpacityProperty, fadeOut);
        }
    }



    private void UpdateUiState()

    {

        var geomPlay = (Geometry)Application.Current.FindResource("GeomPlay");

        var geomPause = (Geometry)Application.Current.FindResource("GeomPause");

        var geomBreak = (Geometry)Application.Current.FindResource("GeomBreak");

        var geomBolt = (Geometry)Application.Current.FindResource("GeomBolt");

        var geomStop = (Geometry)Application.Current.FindResource("GeomStop");

        var geomFlame = (Geometry)Application.Current.FindResource("GeomFlame");

        var geomCheck = (Geometry)Application.Current.FindResource("GeomCheck");

        var geomVault = (Geometry)Application.Current.FindResource("GeomVault");



        SyncHotkeyLabels();
        string mainShortcut = string.IsNullOrWhiteSpace(_storage.Settings.HotkeyMain) ? "Alt+X" : _storage.Settings.HotkeyMain;
        string pauseShortcut = string.IsNullOrWhiteSpace(_storage.Settings.HotkeyPause) ? "Ctrl+Alt+P" : _storage.Settings.HotkeyPause;
        BtnPause.ToolTip = $"Pause / Resume Flow ({pauseShortcut})";

        bool nonNeutral = _storage.Settings.NonNeutralModeEnabled;

        bool vaultEnabled = _storage.Settings.VaultEnabled;

        bool hasVault = vaultEnabled && _storage.Data.VaultBalanceMs > 0;



        switch (_engine.CurrentState)

        {

            case TimerState.Focus:

                bool isExam = _engine.HasValidActiveExam();

                StateLabel.Text = isExam ? "EXAM" : "FLOW";

                StateLabel.Foreground = BrushFlowPillText;

                StateDot.Fill = BrushFlowDot;

                GhostStatusDot.Fill = BrushFlowDot;

                StatePill.Background = BrushFlowPillBg;

                TimerDisplay.Foreground = BrushPaper;



                if (isExam)

                {

                    PathBtnMainIcon.Data = geomCheck;

                    TxtBtnMainLabel.Text = "Attempt Done";

                    BtnMain.ToolTip = $"Finish Exam Attempt & Open Debrief Scorecard ({mainShortcut})";

                    BtnPause.Visibility = Visibility.Collapsed;

                    BtnSecondary.Visibility = Visibility.Collapsed;

                    BtnVaultAdd.Visibility = Visibility.Collapsed;

                    BtnVaultAdd.IsEnabled = false;

                }

                else

                {

                    PathBtnMainIcon.Data = geomBreak;

                    TxtBtnMainLabel.Text = "Break";

                    BtnMain.ToolTip = $"Take Earned Break ({mainShortcut})";

                    BtnPause.Visibility = Visibility.Collapsed;

                    PathBtnSecondaryIcon.Data = geomStop;

                    TxtBtnSecondaryLabel.Visibility = Visibility.Collapsed;

                    BtnSecondary.ToolTip = "Stop / Reset Session";

                    // In Non-Neutral Mode, you cannot Stop during Focus — you must go to Break

                    BtnSecondary.Visibility = nonNeutral ? Visibility.Collapsed : Visibility.Visible;

                    BtnVaultAdd.Visibility = Visibility.Collapsed;

                    BtnVaultAdd.IsEnabled = false;

                }

                break;



            case TimerState.Paused:

                StateLabel.Text = "PAUSED";

                StateLabel.Foreground = BrushPausedPillText;

                StateDot.Fill = BrushPausedDot;

                GhostStatusDot.Fill = BrushPausedDot;

                StatePill.Background = BrushPausedPillBg;

                TimerDisplay.Foreground = BrushOchreLight;



                PathBtnMainIcon.Data = geomPlay;

                TxtBtnMainLabel.Text = "Resume";

                PathBtnPauseIcon.Data = geomBreak;

                BtnPause.ToolTip = "Take Earned Break Now";

                BtnPause.Visibility = Visibility.Visible;

                PathBtnSecondaryIcon.Data = geomStop;

                TxtBtnSecondaryLabel.Visibility = Visibility.Collapsed;

                BtnSecondary.ToolTip = "Stop / Reset Session";

                // In Non-Neutral Mode, you cannot Stop while Paused — you must Resume or Take Break

                BtnSecondary.Visibility = nonNeutral ? Visibility.Collapsed : Visibility.Visible;

                BtnVaultAdd.Visibility = Visibility.Collapsed;

                BtnVaultAdd.IsEnabled = false;

                break;



            case TimerState.Break:

                StateLabel.Text = "BREAK";

                StateLabel.Foreground = BrushBreakPillText;

                StateDot.Fill = BrushBreakDot;

                GhostStatusDot.Fill = BrushBreakDot;

                StatePill.Background = BrushBreakPillBg;

                TimerDisplay.Foreground = BrushPaper;



                PathBtnMainIcon.Data = nonNeutral ? geomPlay : (vaultEnabled ? geomVault : geomCheck);

                TxtBtnMainLabel.Text = nonNeutral ? "Flow" : (vaultEnabled ? "Bank" : "End Break");

                BtnMain.ToolTip = nonNeutral
                    ? $"Start Deep Focus ({mainShortcut})"
                    : (vaultEnabled ? $"Bank Remaining Break to Vault ({mainShortcut})" : $"End Break Early ({mainShortcut})");

                BtnPause.Visibility = Visibility.Collapsed;

                PathBtnSecondaryIcon.Data = geomStop;

                TxtBtnSecondaryLabel.Visibility = Visibility.Collapsed;

                BtnSecondary.ToolTip = "Stop Break / Reset Session";

                BtnSecondary.Visibility = nonNeutral ? Visibility.Collapsed : Visibility.Visible;

                BtnVaultAdd.Visibility = vaultEnabled ? Visibility.Visible : Visibility.Collapsed;

                BtnVaultAdd.IsEnabled = hasVault;

                break;



            case TimerState.Drift:

                StateLabel.Text = "DRIFT";

                StateLabel.Foreground = BrushDriftPillText;

                StateDot.Fill = BrushDriftDot;

                GhostStatusDot.Fill = BrushDriftDot;

                StatePill.Background = BrushDriftPillBg;

                TimerDisplay.Foreground = BrushSealLight;



                PathBtnMainIcon.Data = geomPlay;

                TxtBtnMainLabel.Text = "Flow";

                BtnMain.ToolTip = $"Start Deep Focus ({mainShortcut})";

                BtnPause.Visibility = Visibility.Collapsed;

                PathBtnSecondaryIcon.Data = geomStop;

                TxtBtnSecondaryLabel.Visibility = Visibility.Collapsed;

                BtnSecondary.ToolTip = "Reset to Idle";

                BtnSecondary.Visibility = nonNeutral ? Visibility.Collapsed : Visibility.Visible;

                BtnVaultAdd.Visibility = hasVault ? Visibility.Visible : Visibility.Collapsed;

                BtnVaultAdd.IsEnabled = hasVault;

                MicroCommitmentTrack.Visibility = Visibility.Collapsed;

                break;



            case TimerState.Idle:

            default:

                StateLabel.Text = "IDLE";

                if (ShouldForceFirstBloodAlert)

                {

                    StateLabel.Foreground = BrushSeal;

                    StateDot.Fill = BrushSeal;

                    GhostStatusDot.Fill = BrushSeal;

                    StatePill.Background = BrushDriftPillBg;

                }

                else

                {

                    StateLabel.Foreground = BrushIdlePillText;

                    StateDot.Fill = BrushIdleDot;

                    GhostStatusDot.Fill = BrushFlowDot;

                    StatePill.Background = BrushIdlePillBg;

                }

                TimerDisplay.Foreground = BrushPaper;



                PathBtnMainIcon.Data = geomPlay;

                TxtBtnMainLabel.Text = "Flow";

                BtnMain.ToolTip = $"Start Deep Focus ({mainShortcut})";

                BtnPause.Visibility = Visibility.Collapsed;

                BtnSecondary.Visibility = Visibility.Collapsed;

                BtnVaultAdd.Visibility = hasVault ? Visibility.Visible : Visibility.Collapsed;

                BtnVaultAdd.IsEnabled = hasVault;

                MicroCommitmentTrack.Visibility = Visibility.Collapsed;

                break;

        }



        SetTimerDisplayText(_engine.GetFormattedDisplayTime());

        UpdateTimerSubtitle();

        UpdateTopBarCenterText();

        UpdateMicroCommitmentBar();

        UpdateAmbientButtonVisual();

    }



    public void UpdateVaultDisplay()

    {

        bool vaultEnabled = _storage.Settings.VaultEnabled;

        VaultBadge.Visibility = vaultEnabled ? Visibility.Visible : Visibility.Collapsed;

        long ms = _storage.Data.VaultBalanceMs;

        TimeSpan ts = TimeSpan.FromMilliseconds(ms);

        if (ts.TotalHours >= 1)

        {

            VaultText.Text = $"{(int)ts.TotalHours}h{ts.Minutes:D2}";

        }

        else

        {

            VaultText.Text = $"{ts.Minutes}m";

        }



        bool hasVault = vaultEnabled && ms > 0;

        BtnVaultAdd.IsEnabled = hasVault &&

            (_engine.CurrentState == TimerState.Break ||

             _engine.CurrentState == TimerState.Drift ||

             _engine.CurrentState == TimerState.Idle);

        if (!vaultEnabled)

        {

            BtnVaultAdd.Visibility = Visibility.Collapsed;

        }

        else if (_engine.CurrentState == TimerState.Drift ||

            _engine.CurrentState == TimerState.Idle)

        {

            BtnVaultAdd.Visibility = hasVault ? Visibility.Visible : Visibility.Collapsed;

        }

        UpdateDriftDisplay();

    }



    public void UpdateDriftDisplay()

    {

        bool driftEnabled = _storage.Settings.DriftTrackingEnabled;

        string todayKey = StorageService.GetStudyDateKey();

        long driftMs = 0;

        if (_storage.Data.DailyStats.TryGetValue(todayKey, out var daily))

        {

            driftMs = daily.DriftMs;

        }



        if (_engine.CurrentState == TimerState.Drift)

        {

            driftMs += _engine.GetCurrentDriftMs();

        }

        DriftBadge.Visibility = (driftEnabled && (driftMs >= 60_000 || _engine.CurrentState == TimerState.Drift))
            ? Visibility.Visible
            : Visibility.Collapsed;



        TimeSpan ts = TimeSpan.FromMilliseconds(driftMs);

        if (ts.TotalHours >= 1)

        {

            DriftText.Text = $"{(int)ts.TotalHours}h{ts.Minutes:D2}";

        }

        else

        {

            DriftText.Text = $"{ts.Minutes}m";

        }

    }



    private void ApplyOpacity(double targetOpacity, double durationSeconds = 0.16)

    {

        double clamped = Math.Clamp(targetOpacity, 0.1, 1.0);

        this.Opacity = 1.0;



        if (durationSeconds <= 0.01 || !this.IsLoaded)

        {

            MainContainer.BeginAnimation(UIElement.OpacityProperty, null);

            MainContainer.Opacity = clamped;

            return;

        }



        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

        var animation = new DoubleAnimation

        {

            To = clamped,

            Duration = TimeSpan.FromSeconds(durationSeconds),

            EasingFunction = ease

        };

        MainContainer.BeginAnimation(UIElement.OpacityProperty, animation);

    }



    private void AnimateHoverState(bool showTopBar, bool showActionBar, bool animate = true)

    {

        bool expandCard = showTopBar || showActionBar;

        bool stateChanged = _lastExpandCardState != expandCard;

        _lastExpandCardState = expandCard;



        UpdateAnchorAlignmentAndOrigin();



        MainContainer.Width = expandCard ? ExpandedCardWidth : double.NaN;

        MainContainer.CornerRadius = new CornerRadius(26);

        MainContainer.BorderBrush = (_engine.IsHostageModeActive || ShouldForceFirstBloodAlert)

            ? BrushFirstBloodBorder

            : (expandCard ? BrushMainBorderDefault : BrushMainBorderGhost);

        MainContainer.BorderThickness = _engine.IsHostageModeActive ? new Thickness(1.8) : new Thickness(1.0);



        HeroSection.Padding = expandCard ? new Thickness(20, 8, 20, 4) : new Thickness(15, 9, 18, 10);

        GhostDotContainer.Visibility = expandCard ? Visibility.Collapsed : Visibility.Visible;

        TimerDisplay.FontSize = expandCard ? 68.0 : 34.0;

        TimerDisplay.Margin = expandCard ? new Thickness(0, -6, 0, -4) : new Thickness(0, -3, 0, -2);

        TxtTimerSubtitle.Visibility = expandCard ? Visibility.Visible : Visibility.Collapsed;



        MicroCommitmentTrack.Height = 2.5;

        MicroCommitmentTrack.Margin = new Thickness(0, 15, 0, 3);

        MicroCommitmentTrack.CornerRadius = new CornerRadius(1.25);

        MicroCommitmentBar.Height = 2.5;

        MicroCommitmentBar.CornerRadius = new CornerRadius(1.25);

        if (stateChanged)
        {
            UpdateMicroCommitmentBar();
        }



        TopBar.Visibility = showTopBar ? Visibility.Visible : Visibility.Collapsed;

        ActionBar.Visibility = showActionBar ? Visibility.Visible : Visibility.Collapsed;



        if (stateChanged && animate && this.IsLoaded)

        {

            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };



            if (expandCard)

            {

                // Keep outer bounds at 1.0 so card edges never pull away from the cursor on entry

                HudScaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, null);

                HudScaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, null);

                HudScaleTransform.ScaleX = 1.0;

                HudScaleTransform.ScaleY = 1.0;



                var fadeAnim = new DoubleAnimation

                {

                    From = 0.0,

                    To = 1.0,

                    Duration = TimeSpan.FromMilliseconds(140),

                    EasingFunction = ease

                };

                TopBar.BeginAnimation(UIElement.OpacityProperty, fadeAnim);

                ActionBar.BeginAnimation(UIElement.OpacityProperty, fadeAnim);



                TopBarTranslate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation

                {

                    From = -4.0,

                    To = 0.0,

                    Duration = TimeSpan.FromMilliseconds(150),

                    EasingFunction = ease

                });

                ActionBarTranslate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation

                {

                    From = 4.0,

                    To = 0.0,

                    Duration = TimeSpan.FromMilliseconds(150),

                    EasingFunction = ease

                });

            }

            else

            {

                var scaleAnim = new DoubleAnimation

                {

                    From = 1.04,

                    To = 1.0,

                    Duration = TimeSpan.FromMilliseconds(140),

                    EasingFunction = ease

                };

                HudScaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, scaleAnim);

                HudScaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, scaleAnim);

            }

        }

        else if (!animate || !this.IsLoaded)

        {

            HudScaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, null);

            HudScaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, null);

            HudScaleTransform.ScaleX = 1.0;

            HudScaleTransform.ScaleY = 1.0;

            TopBar.BeginAnimation(UIElement.OpacityProperty, null);

            ActionBar.BeginAnimation(UIElement.OpacityProperty, null);

            TopBar.Opacity = 1.0;

            ActionBar.Opacity = 1.0;

        }



        // Tasks Drawer: collapse on unhover, restore on hover if open

        if (!showActionBar)

        {

            if (!TaskDrawer.IsDragging && !TaskDrawer.IsEditingText)

            {

                TaskDrawer.SetOpen(false, animate: false);

            }

        }

        else if (_isTodoDrawerOpen)

        {

            TaskDrawer.SetOpen(true, animate: stateChanged && animate);

        }

    }



    private void Window_MouseEnter(object sender, MouseEventArgs e)

    {

        _hoverLeaveTimer?.Stop();

        _isHovered = true;

        _keepExpandedUntilInteraction = false;

        SyncVisibilityAndOpacity();

    }



    private void Window_MouseLeave(object sender, MouseEventArgs e)

    {

        if (TaskDrawer.IsDragging || TaskDrawer.IsEditingText) return;



        if (_hoverLeaveTimer == null)

        {

            _hoverLeaveTimer = new DispatcherTimer

            {

                Interval = TimeSpan.FromMilliseconds(45)

            };

            _hoverLeaveTimer.Tick += (s, args) =>

            {

                _hoverLeaveTimer?.Stop();

                if (MainContainer.IsMouseOver || TaskDrawer.IsDragging || _isWindowDragging || TaskDrawer.IsEditingText)

                {

                    return;

                }

                _isHovered = false;

                SyncVisibilityAndOpacity();

            };

        }



        _hoverLeaveTimer.Stop();

        _hoverLeaveTimer.Start();

    }



    private void InteractiveElement_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) =>
        e.Handled = true;

    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)

    {

        if (e.Handled || _engine.IsHostageModeActive) return;



        if (!_storage.Settings.IsLocked && e.ButtonState == MouseButtonState.Pressed)

        {

            double beforeLeft = this.Left;

            double beforeTop = this.Top;

            _isWindowDragging = true;

            try

            {

                DragMove();

                if (Math.Abs(this.Left - beforeLeft) > 0.5 || Math.Abs(this.Top - beforeTop) > 0.5)
                {
                    var workArea = GetCurrentMonitorWorkAreaStruct();
                    double windowHeight = this.ActualHeight > 50.0 ? this.ActualHeight : EstimatedExpandedWindowHeight;

                    var snap = HudDockingCalculator.SnapAfterDrag(
                        this.Left,
                        this.Top,
                        CurrentExpandedWindowWidth,
                        windowHeight,
                        HudMargins,
                        workArea);

                    this.Left = snap.WindowLeft;
                    this.Top = snap.WindowTop;
                    _dockAnchor = snap.Anchor;
                    _needsPostLoadLegacyAnchorSync = false;

                    UpdateAnchorAlignmentAndOrigin();
                    SavePosition();
                }

            }

            catch { }

            finally

            {

                _isWindowDragging = false;

            }

        }

    }



    private void Window_MouseRightButtonUp(object sender, MouseButtonEventArgs e)

    {

        _openDashboardCallback();

    }



    public void ExecuteMainAction()

    {

        switch (_engine.CurrentState)

        {

            case TimerState.Idle:

                _engine.StartFocus();

                break;

            case TimerState.Focus:

                if (_engine.HasValidActiveExam())

                {

                    _engine.FinishExamAttempt();

                }

                else

                {

                    _engine.TakeBreak();

                }

                break;

            case TimerState.Paused:

                _engine.ResumeFocus();

                break;

            case TimerState.Break:

                _engine.EndBreakEarly(); // Banks leftover to vault

                break;

            case TimerState.Drift:

                _engine.StartFocus(); // Drift settled, slate clean

                break;

        }

        UpdateVaultDisplay();

    }



    private void BtnMain_Click(object sender, RoutedEventArgs e)

    {

        ExecuteMainAction();

    }



    private void BtnPause_Click(object sender, RoutedEventArgs e)

    {

        if (_engine.CurrentState == TimerState.Focus)

        {

            _engine.PauseFocus();

        }

        else if (_engine.CurrentState == TimerState.Paused)

        {

            _engine.TakeBreak();

        }

        UpdateVaultDisplay();

    }



    private void BtnSecondary_Click(object sender, RoutedEventArgs e)

    {

        _keepExpandedUntilInteraction = false;

        _engine.Reset();

        UpdateVaultDisplay();

    }



    private void BtnVaultAdd_Click(object sender, RoutedEventArgs e)

    {

        if (_engine.StartOrExtendBreakFromVault(300000))

        {

            UpdateVaultDisplay();

        }

    }



    private void BtnAmbientSound_Click(object sender, RoutedEventArgs e)
    {
        if (AmbientAudioDrawer == null) return;
        bool isOpening = AmbientAudioDrawer.Visibility != Visibility.Visible;
        AmbientAudioDrawer.Visibility = isOpening ? Visibility.Visible : Visibility.Collapsed;
        if (isOpening)
        {
            SyncVolumePopupState();
        }
    }

    private void BtnCloseAmbientDrawer_Click(object sender, RoutedEventArgs e)
    {
        if (AmbientAudioDrawer != null)
        {
            AmbientAudioDrawer.Visibility = Visibility.Collapsed;
        }
    }




    private void BtnAmbientSound_PreviewMouseRightButtonUp(object sender, MouseButtonEventArgs e)

    {

        e.Handled = true; // Crucial: prevents bubbling to Window_MouseRightButtonUp (which opens Dashboard)

        ToggleAmbientDucking();

    }



    private void ToggleAmbientDucking()

    {

        if (_ambientAudio == null) return;



        if (!_isDucked)

        {

            _preDuckVolume = _ambientAudio.Volume;

            double ducked = Math.Max(0.10, Math.Round(_preDuckVolume * 0.5, 2));

            _ambientAudio.SetVolume(ducked);

            _isDucked = true;

        }

        else

        {

            _ambientAudio.SetVolume(_preDuckVolume);

            _isDucked = false;

        }



        SyncVolumePopupState();

        UpdateAmbientButtonVisual();

    }



    private void SliderAmbientVolume_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)

    {

        if (_isSyncingVolumeSlider || _ambientAudio == null) return;

        double newVol = Math.Clamp(e.NewValue / 100.0, 0.0, 1.0);

        _ambientAudio.SetVolume(newVol);

        _isDucked = false;

        if (TxtAmbientVolumePct != null)

        {

            TxtAmbientVolumePct.Text = $"{(int)Math.Round(e.NewValue)}%";

        }

        UpdateAmbientButtonVisual();

    }



    private void SliderAmbientVolume_MouseWheel(object sender, MouseWheelEventArgs e)

    {

        e.Handled = true;

        double delta = e.Delta > 0 ? 0.05 : -0.05;

        _ambientAudio.AdjustVolume(delta);

        _isDucked = false;

        SyncVolumePopupState();

        UpdateAmbientButtonVisual();

    }



    private void BtnAmbientSound_MouseWheel(object sender, MouseWheelEventArgs e)

    {

        e.Handled = true;

        double delta = e.Delta > 0 ? 0.05 : -0.05;

        _ambientAudio.AdjustVolume(delta);

        _isDucked = false;

        SyncVolumePopupState();

        UpdateAmbientButtonVisual();

    }



    private void BtnPopupMute_Click(object sender, RoutedEventArgs e)

    {

        if (_ambientAudio == null) return;

        _ambientAudio.ToggleMute();

        SyncVolumePopupState();

        UpdateAmbientButtonVisual();

    }



    private void SyncVolumePopupState()

    {

        if (SliderAmbientVolume == null || TxtAmbientVolumePct == null || _ambientAudio == null) return;



        _isSyncingVolumeSlider = true;

        try

        {

            int volPct = (int)Math.Round(_ambientAudio.Volume * 100);

            SliderAmbientVolume.Value = volPct;

            TxtAmbientVolumePct.Text = $"{volPct}%";



            if (BtnPopupMute != null && PathPopupMuteIcon != null)

            {

                bool isMuted = _ambientAudio.IsMuted || (_engine.CurrentState == TimerState.Focus && !_ambientAudio.IsPlaying);

                PathPopupMuteIcon.Data = (Geometry)Application.Current.FindResource(isMuted ? "GeomVolumeMute" : "GeomHeadphones");

                BtnPopupMute.Background = isMuted ? CreateFrozenBrush("#33D2482A") : BrushBtnIdleBg;

                PathPopupMuteIcon.Stroke = isMuted ? BrushSeal : BrushBtnIdleFg;

                BtnPopupMute.ToolTip = isMuted ? "Unmute / Play Ambient Sound" : "Mute Ambient Sound";

            }

        }

        finally

        {

            _isSyncingVolumeSlider = false;

        }

    }



    private void UpdateAmbientButtonVisual()

    {

        if (BtnAmbientSound == null) return;

        bool showButton = _storage.Settings.AmbientSoundEnabled;

        BtnAmbientSound.Visibility = showButton ? Visibility.Visible : Visibility.Collapsed;

        if (!showButton && AmbientAudioDrawer != null && AmbientAudioDrawer.Visibility == Visibility.Visible)
        {
            AmbientAudioDrawer.Visibility = Visibility.Collapsed;
        }

        if (!showButton) return;



        bool hasTrack = _ambientAudio.HasTrackFile;

        bool isMuted = _ambientAudio.IsMuted;

        int volPct = (int)Math.Round(_ambientAudio.Volume * 100);



        if (AmbientAudioDrawer != null && AmbientAudioDrawer.Visibility == Visibility.Visible)
        {
            SyncVolumePopupState();
        }



        string duckSuffix = _isDucked ? " · 🦆 Ducked (-50%)" : "";



        if (!hasTrack)

        {

            BtnAmbientSound.Background = BrushBtnIdleBg;

            PathBtnAmbientSoundIcon.Stroke = BrushBtnIdleFg;

            BtnAmbientSound.ToolTip = "Ambient Soundscape: No audio track selected — choose one in Settings";

        }

        else if (!isMuted)

        {

            BtnAmbientSound.Background = BrushBtnActiveBg;

            PathBtnAmbientSoundIcon.Stroke = BrushFlowPillText;

            string stateLabel = _ambientAudio.IsPlaying
                ? "Playing"
                : (_storage.Settings.AmbientAutoStartWithFlow ? "Armed (Plays in Flow)" : "Ready (Manual Play)");

            BtnAmbientSound.ToolTip = $"Ambient Soundscape: ON · {stateLabel} ({volPct}% Volume{duckSuffix})\nLeft-Click: Volume & Mute · Right-Click: 50% Duck · Scroll: Adjust";

        }

        else

        {

            BtnAmbientSound.Background = BrushBtnIdleBg;

            PathBtnAmbientSoundIcon.Stroke = BrushSeal;

            BtnAmbientSound.ToolTip = $"Ambient Soundscape: Muted ({volPct}% Volume)\nLeft-Click: Open drawer to Unmute · Scroll: Adjust";

        }

    }



    private void BtnDashboard_Click(object sender, RoutedEventArgs e)

    {

        _openDashboardCallback();

    }



    private void BtnLock_Click(object sender, RoutedEventArgs e)

    {

        if (_engine.IsHostageModeActive) return;

        _storage.Settings.IsLocked = !_storage.Settings.IsLocked;

        _storage.SaveSettings();

        UpdateLockIcon();

    }



    private void UpdateLockIcon()

    {

        bool locked = _storage.Settings.IsLocked || _engine.IsHostageModeActive;

        var geom = (Geometry)Application.Current.FindResource(locked ? "GeomLock" : "GeomUnlock");

        PathBtnLockIcon.Data = geom;

        BtnLock.Background = locked ? BrushBtnLockedBg : BrushBtnIdleBg;

        BtnLock.Foreground = locked ? BrushSealLight : BrushBtnIdleFg;

        BtnLock.ToolTip = _engine.IsHostageModeActive

            ? "Center-Screen Locked (Start Flow to release)"

            : (locked ? "Position Locked (Click to Unlock)" : "Position Unlocked (Drag to move)");

    }



    private void UpdateTodoButtonAppearance()

    {

        BtnToggleTodos.Background = _isTodoDrawerOpen ? BrushBtnActiveBg : BrushBtnIdleBg;

        BtnToggleTodos.Foreground = _isTodoDrawerOpen ? BrushPaper : BrushBtnIdleFg;

    }



    private void VaultBadge_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)

    {

        e.Handled = true;

        _openDashboardCallback();

    }



    private void DriftBadge_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)

    {

        e.Handled = true;

        if (e.ClickCount >= 2)

        {

            _suppressDriftSingleClick = true;

            _driftClickTimer?.Stop();

            _driftClickTimer = null;



            _storage.ResetTodayDrift();

            UpdateDriftDisplay();

            _notifications.Notify("Overtime Drift Reset", "Today's overtime drift has been cleared to 0m.");

        }

        else

        {

            _suppressDriftSingleClick = false;

        }

    }



    private void DriftBadge_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)

    {

        e.Handled = true;

        if (_suppressDriftSingleClick)

        {

            _suppressDriftSingleClick = false;

            return;

        }



        if (_driftClickTimer != null) return;

        _driftClickTimer = new DispatcherTimer

        {

            Interval = TimeSpan.FromMilliseconds(220)

        };

        _driftClickTimer.Tick += (s, args) =>

        {

            _driftClickTimer?.Stop();

            _driftClickTimer = null;

            if (!_suppressDriftSingleClick)

            {

                _openDashboardCallback();

            }

        };

        _driftClickTimer.Start();

    }



    public void RefreshSettings()

    {

        _engine.ReconcileModuleSettings();

        _engine.EnforceNonNeutralMode();

        _engine.EnsureTimerRunningIfNeeded();

        RegisterConfiguredHotkeys();

        ExamDrawers.RefreshQueue();

        UpdateLockIcon();

        UpdateUiState();

        UpdateVaultDisplay();

        UpdateDriftDisplay();

        UpdateTopBarCenterText();

        UpdateMicroCommitmentBar();

        SyncHostagePositionAndScale();

        ApplyUserHudScale();

        ApplyAnchorPosition(clampToWorkArea: true);

        SyncVisibilityAndOpacity();

    }



    private void UpdateTopBarCenterText()

    {

        var fontDisplay = (System.Windows.Media.FontFamily)Application.Current.FindResource("FontDisplay");

        var fontMono = (System.Windows.Media.FontFamily)Application.Current.FindResource("FontMono");



        // Priority 1: "First Blood" Morning Ignition Protocol (before 15m of focus is completed today)

        if (ShouldForceFirstBloodAlert)

        {

            string bonusTag = StorageService.IsBeforeFirstBloodCutoff() ? " · +1H <10AM" : "";

            TxtMotivation.Text = $"Unstarted · {_engine.GetFormattedUnstartedTime()}{bonusTag}";

            TxtMotivation.FontFamily = fontMono;

            TxtMotivation.FontSize = 10.5;

            TxtMotivation.Foreground = BrushSealLight;

            TxtMotivation.FontStyle = FontStyles.Normal;

            TxtMotivation.FontWeight = FontWeights.Medium;

            TxtMotivation.Visibility = Visibility.Visible;

            return;

        }



        // Priority 2: Pin Top #1 Uncompleted Task during FLOW or PAUSED

        if ((_engine.CurrentState == TimerState.Focus || _engine.CurrentState == TimerState.Paused) &&

            _storage.Settings.PinTopTaskInFlow &&

            !string.IsNullOrWhiteSpace(TaskDrawer.TopTaskTitle))

        {

            TxtMotivation.Text = TaskDrawer.TopTaskTitle;

            TxtMotivation.FontFamily = fontDisplay;

            TxtMotivation.FontSize = 13.0;

            TxtMotivation.Foreground = BrushPaper;

            TxtMotivation.FontStyle = FontStyles.Italic;

            TxtMotivation.FontWeight = FontWeights.Normal;

            TxtMotivation.Visibility = Visibility.Visible;

            return;

        }



        // Priority 3: Custom Motivational Text (with {gate_days} token interpolation)

        var text = AppSettings.FormatMotivationalText(_storage.Settings.MotivationText);

        if (string.IsNullOrWhiteSpace(text))

        {

            TxtMotivation.Text = "";

            TxtMotivation.Visibility = Visibility.Collapsed;

        }

        else

        {

            TxtMotivation.Text = text;

            TxtMotivation.FontFamily = fontDisplay;

            TxtMotivation.FontSize = 13;

            TxtMotivation.Foreground = BrushPaperMuted;

            TxtMotivation.FontStyle = FontStyles.Italic;

            TxtMotivation.FontWeight = FontWeights.Normal;

            TxtMotivation.Visibility = Visibility.Visible;

        }

    }



    private void BtnToggleTodos_Click(object sender, RoutedEventArgs e)

    {

        _isTodoDrawerOpen = !_isTodoDrawerOpen;

        UpdateTodoButtonAppearance();

        TaskDrawer.SetOpen(_isTodoDrawerOpen);

    }



    private void OnTaskRowsRendered()
    {
        TxtTodoBtnCount.Text = TaskDrawer.CountLabel;
        UpdateTopBarCenterText();
        if (_isTodoDrawerOpen && (ShouldShowActionBar || !_storage.Settings.GhostModeEnabled))
            TaskDrawer.SetOpen(true, animate: false);
    }

    private void OnTaskInteractionEnded()
    {
        if (MainContainer.IsMouseOver) return;

        _isHovered = false;
        SyncVisibilityAndOpacity();
    }

    private void AnimateTaskDrawerCollapse()
    {
        HudScaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation
        {
            From = 1.02,
            To = 1.0,
            Duration = TimeSpan.FromMilliseconds(130),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        });
    }

    private void OnExamSubtitleRequested(string text)
    {
        TxtTimerSubtitle.Text = text;
        SyncVisibilityAndOpacity();
    }

    private void OnExamAttentionRequested(bool showWindow)
    {
        _keepExpandedUntilInteraction = true;
        if (showWindow) Show();
        SyncVisibilityAndOpacity();
    }

    private void OnExamAttentionReleased()
    {
        _keepExpandedUntilInteraction = false;
        UpdateUiState();
        SyncVisibilityAndOpacity();
    }

    private void PaintExamHazard(bool active)
    {
        MainContainer.BorderBrush = active ? BrushMeltdownBorder : BrushMainBorderDefault;
        MainContainer.BorderThickness = new Thickness(active ? 1.5 : 1.0);
    }

    public void PromptDebriefForTest(ScheduledTestItem test) => ExamDrawers.PromptDebriefForTest(test);
}
