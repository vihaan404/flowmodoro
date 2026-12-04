using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Flowmodoro.Models;
using Flowmodoro.Services;
using UserControl = System.Windows.Controls.UserControl;
using TextBox = System.Windows.Controls.TextBox;
using Button = System.Windows.Controls.Button;
using MessageBox = System.Windows.MessageBox;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace Flowmodoro.Views.Tabs;

public partial class SettingsTabView : UserControl
{
    private StorageService? _storage;
    private HudWindow? _hudWindow;
    private TimerEngine? _engine;
    private AmbientAudioService? _ambientAudio;
    private Action? _requestSettingsSave;
    private Action? _onDataChanged;
    private Action? _onModulesChanged;
    private bool _isInitializing;
    private Button? _recordingHotkeyButton;

    public ScrollViewer ScrollViewer => SettingsScrollViewer;

    public SettingsTabView()
    {
        InitializeComponent();
    }

    public void Initialize(
        StorageService storage,
        HudWindow hudWindow,
        TimerEngine engine,
        AmbientAudioService? ambientAudio,
        Action? onDataChanged = null,
        Action? onModulesChanged = null,
        Action? requestSettingsSave = null)
    {
        _storage = storage;
        _hudWindow = hudWindow;
        _engine = engine;
        _ambientAudio = ambientAudio;
        _onDataChanged = onDataChanged;
        _onModulesChanged = onModulesChanged;
        _requestSettingsSave = requestSettingsSave ?? storage.SaveSettings;

        if (_ambientAudio != null)
        {
            _ambientAudio.StatusChanged += () => Dispatcher.InvokeAsync(SyncAmbientUiState);
        }

        LoadSettingsUi();
    }

    public void LoadSettingsUi()
    {
        if (_storage == null) return;

        _isInitializing = true;
        try
        {
            ApplySettingsToControls(_storage.Settings);
        }
        finally
        {
            _isInitializing = false;
        }
    }

    private void ApplySettingsToControls(AppSettings s)
    {
        // Chapter 0: Features & Modules
        ChkVaultEnabled.IsChecked = s.VaultEnabled;
        ChkDriftTrackingEnabled.IsChecked = s.DriftTrackingEnabled;
        ChkAggressiveDriftAlertEnabled.IsChecked = s.AggressiveDriftAlertEnabled;
        ChkTestArenaEnabled.IsChecked = s.TestArenaEnabled;
        UpdateModuleDependentControls(s);

        ChkStartWithWindows.IsChecked = s.StartWithWindows || StartupHelper.IsRegistered();
        ChkAutoUnrollTasks.IsChecked = s.AutoUnrollTasks;
        ChkFirstBlood.IsChecked = s.FirstBloodEnabled;
        ChkMicroCommitmentBar.IsChecked = s.MicroCommitmentBarEnabled;
        ChkNonNeutralMode.IsChecked = s.NonNeutralModeEnabled;

        ChkGhostMode.IsChecked = s.GhostModeEnabled;
        UpdateGhostOpacityPanelState(s.GhostModeEnabled);
        SliderIdleOpacity.Value = Math.Round(s.IdleOpacity * 100);
        TxtIdleOpacity.Text = $"{(int)SliderIdleOpacity.Value}%";
        if (PreviewIdlePill != null) PreviewIdlePill.Opacity = s.IdleOpacity;

        SliderHoverOpacity.Value = Math.Round(s.HoverOpacity * 100);
        TxtHoverOpacity.Text = $"{(int)SliderHoverOpacity.Value}%";
        if (PreviewHoverPill != null) PreviewHoverPill.Opacity = s.HoverOpacity;

        double clampedHudScale = Math.Clamp(s.FontSizeScale, 0.75, 1.25);
        if (SliderHudScale != null) SliderHudScale.Value = Math.Round(clampedHudScale * 100);
        if (TxtHudScale != null) TxtHudScale.Text = $"{(int)Math.Round(clampedHudScale * 100)}%";

        ChkLockPosition.IsChecked = s.IsLocked;
        ChkPinTopTask.IsChecked = s.PinTopTaskInFlow;
        TxtMotivationSetting.Text = s.MotivationText ?? "";

        // Ratio
        if (Math.Abs(s.FocusToBreakRatio - 5.0) < 0.01) RadioRatio5.IsChecked = true;
        else if (Math.Abs(s.FocusToBreakRatio - 4.0) < 0.01) RadioRatio4.IsChecked = true;
        else if (Math.Abs(s.FocusToBreakRatio - 3.0) < 0.01) RadioRatio3.IsChecked = true;
        else
        {
            RadioRatioCustom.IsChecked = true;
            TxtCustomRatio.Text = s.FocusToBreakRatio.ToString("F1");
        }

        // Sound & Notifications
        SliderVolume.Value = Math.Round(s.Volume * 100);
        TxtVolume.Text = $"{(int)SliderVolume.Value}%";

        CboFocusSound.ItemsSource = SoundHelper.PresetNames;
        CboFocusSound.SelectedItem = s.FocusStartSound;
        TxtFocusCustomFile.Text = string.IsNullOrEmpty(s.FocusStartCustomFile) ? "" : System.IO.Path.GetFileName(s.FocusStartCustomFile);
        BtnBrowseFocusSound.IsEnabled = s.FocusStartSound == SoundHelper.CustomSoundOption;

        CboBreakSound.ItemsSource = SoundHelper.PresetNames;
        CboBreakSound.SelectedItem = s.BreakStartSound;
        TxtBreakCustomFile.Text = string.IsNullOrEmpty(s.BreakStartCustomFile) ? "" : System.IO.Path.GetFileName(s.BreakStartCustomFile);
        BtnBrowseBreakSound.IsEnabled = s.BreakStartSound == SoundHelper.CustomSoundOption;

        CboOvertimeSound.ItemsSource = SoundHelper.PresetNames;
        CboOvertimeSound.SelectedItem = s.OvertimeSound;
        TxtOvertimeCustomFile.Text = string.IsNullOrEmpty(s.OvertimeCustomFile) ? "" : System.IO.Path.GetFileName(s.OvertimeCustomFile);
        BtnBrowseOvertimeSound.IsEnabled = s.OvertimeSound == SoundHelper.CustomSoundOption;

        ChkPlaySound.IsChecked = s.PlaySound;

        // Global Hotkeys
        SyncHotkeyUiState();

        // Ambient Focus Soundscape
        ChkAmbientEnabled.IsChecked = s.AmbientSoundEnabled;
        ChkAmbientAutoStart.IsChecked = s.AmbientAutoStartWithFlow;
        SliderAmbientVolume.Value = Math.Round(s.AmbientSoundVolume * 100);
        TxtAmbientVolume.Text = $"{(int)SliderAmbientVolume.Value}%";
        SyncAmbientUiState();
    }

    public void SyncHotkeyUiState()
    {
        if (_storage == null) return;
        var s = _storage.Settings;

        if (BtnHotkeyMain != null && _recordingHotkeyButton != BtnHotkeyMain)
            BtnHotkeyMain.Content = string.IsNullOrWhiteSpace(s.HotkeyMain) ? "Alt+X" : s.HotkeyMain;
        if (BtnHotkeyPause != null && _recordingHotkeyButton != BtnHotkeyPause)
            BtnHotkeyPause.Content = string.IsNullOrWhiteSpace(s.HotkeyPause) ? "Ctrl+Alt+P" : s.HotkeyPause;
        if (BtnHotkeyTasks != null && _recordingHotkeyButton != BtnHotkeyTasks)
            BtnHotkeyTasks.Content = string.IsNullOrWhiteSpace(s.HotkeyToggleTasks) ? "Ctrl+Alt+T" : s.HotkeyToggleTasks;
        if (BtnHotkeyCompleteTop != null && _recordingHotkeyButton != BtnHotkeyCompleteTop)
            BtnHotkeyCompleteTop.Content = string.IsNullOrWhiteSpace(s.HotkeyCompleteTopTask) ? "Ctrl+Alt+D" : s.HotkeyCompleteTopTask;

        if (_hudWindow != null)
        {
            if (TxtHotkeyMainConflict != null)
            {
                TxtHotkeyMainConflict.Text = "In use by another app — click button to rebind or use mouse";
                TxtHotkeyMainConflict.Visibility = _hudWindow.IsMainHotkeyRegistered ? Visibility.Collapsed : Visibility.Visible;
            }
            if (TxtHotkeyPauseConflict != null)
            {
                TxtHotkeyPauseConflict.Text = "In use by another app — click button to rebind";
                TxtHotkeyPauseConflict.Visibility = _hudWindow.IsPauseHotkeyRegistered ? Visibility.Collapsed : Visibility.Visible;
            }
            if (TxtHotkeyTasksConflict != null)
            {
                TxtHotkeyTasksConflict.Text = "In use by another app — click button to rebind";
                TxtHotkeyTasksConflict.Visibility = _hudWindow.IsTodosHotkeyRegistered ? Visibility.Collapsed : Visibility.Visible;
            }
            if (TxtHotkeyCompleteConflict != null)
            {
                TxtHotkeyCompleteConflict.Text = "In use by another app — click button to rebind";
                TxtHotkeyCompleteConflict.Visibility = _hudWindow.IsCompleteTopHotkeyRegistered ? Visibility.Collapsed : Visibility.Visible;
            }
        }
    }

    private void BtnHotkey_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn) return;

        if (_recordingHotkeyButton != null && _recordingHotkeyButton != btn)
        {
            _recordingHotkeyButton = null;
            SyncHotkeyUiState();
        }

        _recordingHotkeyButton = btn;
        btn.Content = "Press keys… (Esc)";
        btn.Focus();
    }

    private void BtnHotkey_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_recordingHotkeyButton != null && ReferenceEquals(sender, _recordingHotkeyButton))
        {
            _recordingHotkeyButton = null;
            SyncHotkeyUiState();
        }
    }

    private void BtnHotkey_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_storage == null || _recordingHotkeyButton == null || !ReferenceEquals(sender, _recordingHotkeyButton))
            return;

        e.Handled = true;
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;

        if (key == Key.Escape)
        {
            _recordingHotkeyButton = null;
            SyncHotkeyUiState();
            return;
        }

        if (HotkeyParser.IsModifierKey(key))
            return;

        ModifierKeys mods = Keyboard.Modifiers;
        if (!HotkeyParser.TryBuildFromKeyInput(mods, key, out var parsed))
        {
            _recordingHotkeyButton.Content = "Add Ctrl/Alt/Shift + key";
            return;
        }

        string tag = _recordingHotkeyButton.Tag as string ?? "";
        _recordingHotkeyButton = null;

        if (_hudWindow != null)
        {
            if (!_hudWindow.TryRebindHotkey(tag, parsed.Normalized, out string? errorMessage))
            {
                SyncHotkeyUiState();
                TextBlock? conflictLabel = tag switch
                {
                    "Main" => TxtHotkeyMainConflict,
                    "Pause" => TxtHotkeyPauseConflict,
                    "Tasks" => TxtHotkeyTasksConflict,
                    "CompleteTop" => TxtHotkeyCompleteConflict,
                    _ => null
                };
                if (conflictLabel != null && !string.IsNullOrWhiteSpace(errorMessage))
                {
                    conflictLabel.Text = errorMessage;
                    conflictLabel.Visibility = Visibility.Visible;
                }
                return;
            }
        }
        else
        {
            switch (tag)
            {
                case "Main": _storage.Settings.HotkeyMain = parsed.Normalized; break;
                case "Pause": _storage.Settings.HotkeyPause = parsed.Normalized; break;
                case "Tasks": _storage.Settings.HotkeyToggleTasks = parsed.Normalized; break;
                case "CompleteTop": _storage.Settings.HotkeyCompleteTopTask = parsed.Normalized; break;
            }
            _storage.SaveSettings();
        }

        SyncHotkeyUiState();
    }

    private void BtnResetHotkeys_Click(object sender, RoutedEventArgs e)
    {
        if (_storage == null) return;
        _recordingHotkeyButton = null;
        _storage.Settings.HotkeyMain = "Alt+X";
        _storage.Settings.HotkeyPause = "Ctrl+Alt+P";
        _storage.Settings.HotkeyToggleTasks = "Ctrl+Alt+T";
        _storage.Settings.HotkeyCompleteTopTask = "Ctrl+Alt+D";
        _storage.SaveSettings();
        _hudWindow?.RefreshSettings();
        SyncHotkeyUiState();
    }

    public void SyncAmbientUiState()
    {
        if (TxtAmbientTrackTitle == null || TxtAmbientTrackPath == null || BtnTestAmbient == null) return;
        if (_ambientAudio != null)
        {
            bool hasCustom = !string.IsNullOrWhiteSpace(_storage?.Settings.AmbientCustomFile);
            if (!string.IsNullOrWhiteSpace(_ambientAudio.LastPlaybackError))
            {
                TxtAmbientTrackTitle.Text = "TRACK: Could not play this audio file";
                TxtAmbientTrackPath.Text = _ambientAudio.LastPlaybackError;
            }
            else if (_ambientAudio.HasTrackFile && !string.IsNullOrWhiteSpace(_ambientAudio.TrackPath))
            {
                TxtAmbientTrackTitle.Text = $"TRACK: {System.IO.Path.GetFileName(_ambientAudio.TrackPath)} · Ready";
                TxtAmbientTrackPath.Text = _ambientAudio.TrackPath;
            }
            else
            {
                TxtAmbientTrackTitle.Text = "TRACK: No ambient audio file selected (optional)";
                TxtAmbientTrackPath.Text = "Click Browse… to choose any .mp3, .wav, or .m4a file on your PC";
            }

            if (BtnClearAmbient != null)
            {
                BtnClearAmbient.Visibility = hasCustom ? Visibility.Visible : Visibility.Collapsed;
            }

            BtnTestAmbient.Content = _ambientAudio.IsPlaying ? "⏹ Stop" : "▶ Test";
            BtnTestAmbient.IsEnabled = _ambientAudio.HasTrackFile;
        }
    }

    private void UpdateModuleDependentControls(AppSettings s)
    {
        if (PanelAggressiveDriftOption != null)
        {
            PanelAggressiveDriftOption.IsEnabled = s.DriftTrackingEnabled;
            PanelAggressiveDriftOption.Opacity = s.DriftTrackingEnabled ? 1.0 : 0.48;
        }

        if (BadgeFirstBloodVault != null)
            BadgeFirstBloodVault.Visibility = s.VaultEnabled ? Visibility.Visible : Visibility.Collapsed;
        if (TxtFirstBloodSubtitle != null)
        {
            TxtFirstBloodSubtitle.Text = s.VaultEnabled
                ? "Strictly 1x/day: complete your first 15m of Flow before 10:00 AM to bank +1h into Vault"
                : "Keep the HUD visible each morning until you finish your first 15m of Flow";
        }

        if (BtnDepositVault != null)
            BtnDepositVault.Visibility = s.VaultEnabled ? Visibility.Visible : Visibility.Collapsed;
        if (BtnClearVault != null)
            BtnClearVault.Visibility = s.VaultEnabled ? Visibility.Visible : Visibility.Collapsed;
        if (BtnClearMeltdown != null)
            BtnClearMeltdown.Visibility = s.TestArenaEnabled ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SliderIdleOpacity_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isInitializing || TxtIdleOpacity == null || _storage == null) return;
        TxtIdleOpacity.Text = $"{(int)SliderIdleOpacity.Value}%";
        double opacity = SliderIdleOpacity.Value / 100.0;
        if (PreviewIdlePill != null) PreviewIdlePill.Opacity = opacity;
        _storage.Settings.IdleOpacity = opacity;
        _requestSettingsSave?.Invoke();
        _hudWindow?.RefreshSettings();
    }

    private void SliderHoverOpacity_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isInitializing || TxtHoverOpacity == null || _storage == null) return;
        TxtHoverOpacity.Text = $"{(int)SliderHoverOpacity.Value}%";
        double opacity = SliderHoverOpacity.Value / 100.0;
        if (PreviewHoverPill != null) PreviewHoverPill.Opacity = opacity;
        _storage.Settings.HoverOpacity = opacity;
        _requestSettingsSave?.Invoke();
        _hudWindow?.RefreshSettings();
    }

    private void SliderHudScale_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isInitializing || TxtHudScale == null || _storage == null) return;
        int pct = (int)Math.Round(SliderHudScale.Value);
        TxtHudScale.Text = $"{pct}%";
        _storage.Settings.FontSizeScale = Math.Clamp(pct / 100.0, 0.75, 1.25);
        _requestSettingsSave?.Invoke();
        _hudWindow?.RefreshSettings();
    }

    public void ApplyResponsiveLayout(bool compact)
    {
        if (SettingsContentStack != null)
            SettingsContentStack.Margin = compact ? new Thickness(20, 6, 20, 48) : new Thickness(32, 8, 32, 80);

        var colWidth = new GridLength(compact ? 155 : 210);
        var gapWidth = new GridLength(compact ? 20 : 32);
        double numSize = compact ? 40 : 54;
        double titleSize = compact ? 19 : 23;

        foreach (var col in new[] { ColChapter0, ColChapter1, ColChapter2, ColChapter3 })
            if (col != null) col.Width = colWidth;
        foreach (var gap in new[] { GapChapter0, GapChapter1, GapChapter2, GapChapter3 })
            if (gap != null) gap.Width = gapWidth;
        foreach (var num in new[] { NumChapter0, NumChapter1, NumChapter2, NumChapter3 })
            if (num != null) num.FontSize = numSize;
        foreach (var title in new[] { TitleChapter0, TitleChapter1, TitleChapter2, TitleChapter3 })
            if (title != null) title.FontSize = titleSize;
    }

    private void SettingChanged(object sender, RoutedEventArgs e)
    {
        if (_isInitializing || _storage == null) return;

        bool startWithWindows = ChkStartWithWindows.IsChecked ?? false;
        if (_storage.Settings.StartWithWindows != startWithWindows)
        {
            bool applied = StartupHelper.SetStartup(startWithWindows);
            if (applied)
            {
                _storage.Settings.StartWithWindows = startWithWindows;
            }
            else
            {
                _isInitializing = true;
                try { ChkStartWithWindows.IsChecked = _storage.Settings.StartWithWindows; }
                finally { _isInitializing = false; }
            }
        }

        _storage.Settings.VaultEnabled = ChkVaultEnabled.IsChecked ?? false;
        _storage.Settings.DriftTrackingEnabled = ChkDriftTrackingEnabled.IsChecked ?? false;
        _storage.Settings.AggressiveDriftAlertEnabled = ChkAggressiveDriftAlertEnabled.IsChecked ?? false;
        _storage.Settings.TestArenaEnabled = ChkTestArenaEnabled.IsChecked ?? false;
        UpdateModuleDependentControls(_storage.Settings);

        _storage.Settings.AutoUnrollTasks = ChkAutoUnrollTasks.IsChecked ?? false;
        _storage.Settings.FirstBloodEnabled = ChkFirstBlood.IsChecked ?? false;
        _storage.Settings.MicroCommitmentBarEnabled = ChkMicroCommitmentBar.IsChecked ?? true;
        _storage.Settings.NonNeutralModeEnabled = ChkNonNeutralMode.IsChecked ?? false;
        _storage.Settings.GhostModeEnabled = ChkGhostMode.IsChecked ?? true;
        UpdateGhostOpacityPanelState(_storage.Settings.GhostModeEnabled);
        _storage.Settings.IsLocked = ChkLockPosition.IsChecked ?? false;
        _storage.Settings.PinTopTaskInFlow = ChkPinTopTask.IsChecked ?? true;
        _storage.Settings.PlaySound = ChkPlaySound.IsChecked ?? true;

        bool ambientEnabled = ChkAmbientEnabled.IsChecked ?? false;
        if (_ambientAudio != null)
        {
            _ambientAudio.IsEnabled = ambientEnabled;
        }
        else
        {
            _storage.Settings.AmbientSoundEnabled = ambientEnabled;
        }
        _storage.Settings.AmbientAutoStartWithFlow = ChkAmbientAutoStart.IsChecked ?? false;

        _storage.SaveSettings();
        _onModulesChanged?.Invoke();
        _hudWindow?.RefreshSettings();
        SyncAmbientUiState();
    }

    private void SliderAmbientVolume_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isInitializing || TxtAmbientVolume == null) return;
        TxtAmbientVolume.Text = $"{(int)SliderAmbientVolume.Value}%";
        double volume = SliderAmbientVolume.Value / 100.0;
        _ambientAudio?.SetVolume(volume);
    }

    private void BtnBrowseAmbient_Click(object sender, RoutedEventArgs e)
    {
        if (_ambientAudio == null || _storage == null) return;
        string? file = BrowseAudioFile("Select Ambient Focus Track");
        if (file != null)
        {
            _ambientAudio.SetCustomTrackPath(file);
            if (!_storage.Settings.AmbientSoundEnabled)
            {
                _storage.Settings.AmbientSoundEnabled = true;
                _storage.SaveSettings();
                _isInitializing = true;
                try { ChkAmbientEnabled.IsChecked = true; }
                finally { _isInitializing = false; }
                _hudWindow?.RefreshSettings();
            }
            SyncAmbientUiState();
        }
    }

    private void BtnClearAmbient_Click(object sender, RoutedEventArgs e)
    {
        if (_ambientAudio == null) return;
        _ambientAudio.SetCustomTrackPath(null);
        SyncAmbientUiState();
    }

    private void BtnTestAmbient_Click(object sender, RoutedEventArgs e)
    {
        if (_ambientAudio == null) return;
        if (_ambientAudio.IsPlaying)
        {
            _ambientAudio.Stop();
            BtnTestAmbient.Content = "▶ Test";
        }
        else
        {
            _ambientAudio.Play();
            BtnTestAmbient.Content = "⏹ Stop";
        }
    }

    private void TxtMotivationSetting_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isInitializing || _storage == null) return;
        _storage.Settings.MotivationText = TxtMotivationSetting.Text;
        _requestSettingsSave?.Invoke();
        _hudWindow?.RefreshSettings();
    }

    private void BtnClearMotivation_Click(object sender, RoutedEventArgs e)
    {
        TxtMotivationSetting.Text = "";
    }

    private void RatioRadio_Checked(object sender, RoutedEventArgs e)
    {
        if (_isInitializing || _storage == null) return;

        if (RadioRatio5.IsChecked == true) _storage.Settings.FocusToBreakRatio = 5.0;
        else if (RadioRatio4.IsChecked == true) _storage.Settings.FocusToBreakRatio = 4.0;
        else if (RadioRatio3.IsChecked == true) _storage.Settings.FocusToBreakRatio = 3.0;
        else if (RadioRatioCustom.IsChecked == true)
        {
            if (TryParseValidRatio(TxtCustomRatio.Text, out double custom))
            {
                _storage.Settings.FocusToBreakRatio = custom;
            }
        }

        _storage.SaveSettings();
        _hudWindow?.RefreshSettings();
    }

    private void TxtCustomRatio_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isInitializing || _storage == null || RadioRatioCustom.IsChecked != true) return;
        if (TryParseValidRatio(TxtCustomRatio.Text, out double custom))
        {
            _storage.Settings.FocusToBreakRatio = custom;
            _requestSettingsSave?.Invoke();
            _hudWindow?.RefreshSettings();
        }
    }

    private static bool TryParseValidRatio(string? raw, out double ratio)
    {
        ratio = 0;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        if (!double.TryParse(raw.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double parsed))
            return false;
        if (!double.IsFinite(parsed) || parsed < 1.0 || parsed > 20.0)
            return false;

        ratio = parsed;
        return true;
    }

    private void BtnResetPosition_Click(object sender, RoutedEventArgs e)
    {
        _hudWindow?.ResetToTopCenter();
    }

    private void BtnDepositVault_Click(object sender, RoutedEventArgs e)
    {
        if (_storage == null) return;
        _storage.AddVaultBalance(600000); // 10 minutes
        _onDataChanged?.Invoke();
        _hudWindow?.UpdateVaultDisplay();
    }

    private void BtnClearVault_Click(object sender, RoutedEventArgs e)
    {
        if (_storage == null) return;
        _storage.Data.VaultBalanceMs = 0;
        _storage.SaveData();
        _onDataChanged?.Invoke();
        _hudWindow?.UpdateVaultDisplay();
    }

    private void SliderVolume_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isInitializing || TxtVolume == null || _storage == null) return;
        TxtVolume.Text = $"{(int)SliderVolume.Value}%";
        _storage.Settings.Volume = SliderVolume.Value / 100.0;
        _requestSettingsSave?.Invoke();
    }

    private void CboFocusSound_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing || _storage == null) return;
        string? selected = CboFocusSound.SelectedItem as string;
        if (selected == null) return;

        _storage.Settings.FocusStartSound = selected;
        BtnBrowseFocusSound.IsEnabled = selected == SoundHelper.CustomSoundOption;
        _storage.SaveSettings();
    }

    private void BtnBrowseFocusSound_Click(object sender, RoutedEventArgs e)
    {
        if (_storage == null) return;
        string? file = BrowseAudioFile("Select Focus Start Sound");
        if (file != null)
        {
            _storage.Settings.FocusStartCustomFile = file;
            _storage.Settings.FocusStartSound = SoundHelper.CustomSoundOption;
            CboFocusSound.SelectedItem = SoundHelper.CustomSoundOption;
            TxtFocusCustomFile.Text = System.IO.Path.GetFileName(file);
            _storage.SaveSettings();
            SoundHelper.Play(SoundHelper.CustomSoundOption, file, _storage.Settings.Volume);
        }
    }

    private void BtnTestFocusSound_Click(object sender, RoutedEventArgs e)
    {
        if (_storage == null) return;
        string selected = CboFocusSound.SelectedItem as string ?? SoundHelper.PresetNames[0];
        SoundHelper.Play(selected, _storage.Settings.FocusStartCustomFile, _storage.Settings.Volume);
    }

    private void CboBreakSound_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing || _storage == null) return;
        string? selected = CboBreakSound.SelectedItem as string;
        if (selected == null) return;

        _storage.Settings.BreakStartSound = selected;
        BtnBrowseBreakSound.IsEnabled = selected == SoundHelper.CustomSoundOption;
        _storage.SaveSettings();
    }

    private void BtnBrowseBreakSound_Click(object sender, RoutedEventArgs e)
    {
        if (_storage == null) return;
        string? file = BrowseAudioFile("Select Break Start Sound");
        if (file != null)
        {
            _storage.Settings.BreakStartCustomFile = file;
            _storage.Settings.BreakStartSound = SoundHelper.CustomSoundOption;
            CboBreakSound.SelectedItem = SoundHelper.CustomSoundOption;
            TxtBreakCustomFile.Text = System.IO.Path.GetFileName(file);
            _storage.SaveSettings();
            SoundHelper.Play(SoundHelper.CustomSoundOption, file, _storage.Settings.Volume);
        }
    }

    private void BtnTestBreakSound_Click(object sender, RoutedEventArgs e)
    {
        if (_storage == null) return;
        string selected = CboBreakSound.SelectedItem as string ?? SoundHelper.PresetNames[0];
        SoundHelper.Play(selected, _storage.Settings.BreakStartCustomFile, _storage.Settings.Volume);
    }

    private void CboOvertimeSound_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing || _storage == null) return;
        string? selected = CboOvertimeSound.SelectedItem as string;
        if (selected == null) return;

        _storage.Settings.OvertimeSound = selected;
        BtnBrowseOvertimeSound.IsEnabled = selected == SoundHelper.CustomSoundOption;
        _storage.SaveSettings();
    }

    private void BtnBrowseOvertimeSound_Click(object sender, RoutedEventArgs e)
    {
        if (_storage == null) return;
        string? file = BrowseAudioFile("Select Overtime Alert Sound");
        if (file != null)
        {
            _storage.Settings.OvertimeCustomFile = file;
            _storage.Settings.OvertimeSound = SoundHelper.CustomSoundOption;
            CboOvertimeSound.SelectedItem = SoundHelper.CustomSoundOption;
            TxtOvertimeCustomFile.Text = System.IO.Path.GetFileName(file);
            _storage.SaveSettings();
            SoundHelper.Play(SoundHelper.CustomSoundOption, file, _storage.Settings.Volume);
        }
    }

    private void BtnTestOvertimeSound_Click(object sender, RoutedEventArgs e)
    {
        if (_storage == null) return;
        string selected = CboOvertimeSound.SelectedItem as string ?? SoundHelper.PresetNames[5];
        SoundHelper.Play(selected, _storage.Settings.OvertimeCustomFile, _storage.Settings.Volume);
    }

    private void BtnClearMeltdown_Click(object sender, RoutedEventArgs e)
    {
        if (_engine == null) return;
        _engine.ClearMeltdownManual();
        MessageBox.Show("Meltdown hazard state cleared. Normal interface restored.", "Flowmodoro Dev Mode", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void UpdateGhostOpacityPanelState(bool enabled)
    {
        if (PanelGhostOpacityControls == null) return;
        PanelGhostOpacityControls.IsEnabled = enabled;
        PanelGhostOpacityControls.Opacity = enabled ? 1.0 : 0.45;
    }

    private static string? BrowseAudioFile(string title)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = title,
            Filter = "Audio Files (*.mp3;*.wav;*.m4a)|*.mp3;*.wav;*.m4a|All Files (*.*)|*.*",
            CheckFileExists = true
        };
        return dlg.ShowDialog() == true ? dlg.FileName : null;
    }
}
