using System;
using System.Globalization;
using System.Text.RegularExpressions;
using Flowmodoro.Services;

namespace Flowmodoro.Models;

public class AppSettings
{
    public const int CurrentSettingsSchemaVersion = 2;

    // 0 indicates a pre-v2 settings.json file (migrated automatically on load to preserve existing power-user setup).
    public int SettingsSchemaVersion { get; set; } = 0;

    // Feature Modules (Minimal Mode defaults for brand-new installs)
    public bool VaultEnabled { get; set; } = false;
    public bool DriftTrackingEnabled { get; set; } = false;
    public bool AggressiveDriftAlertEnabled { get; set; } = false;
    public bool TestArenaEnabled { get; set; } = false;

    public double IdleOpacity { get; set; } = 0.25;
    public double HoverOpacity { get; set; } = 1.0;
    public bool GhostModeEnabled { get; set; } = true;
    public double FocusToBreakRatio { get; set; } = 5.0; // 5:1 means focus / 5 = break
    public bool PlaySound { get; set; } = true;
    public bool ShowToast { get; set; } = false;

    // Global Keyboard Shortcuts (customizable in Settings)
    public string HotkeyMain { get; set; } = "Alt+X";
    public string HotkeyPause { get; set; } = "Ctrl+Alt+P";
    public string HotkeyToggleTasks { get; set; } = "Ctrl+Alt+T";
    public string HotkeyCompleteTopTask { get; set; } = "Ctrl+Alt+D";
    public double? WindowLeft { get; set; } = null;
    public double? WindowTop { get; set; } = null;
    public double? WindowCenterX { get; set; } = null;
    public double? WindowAnchorY { get; set; } = null;
    public string? WindowHorizontalAnchor { get; set; } = null;
    public string? WindowVerticalAnchor { get; set; } = null;
    public bool IsLocked { get; set; } = false;
    public double FontSizeScale { get; set; } = 1.0; // 0.8 to 1.5
    public bool StartWithWindows { get; set; } = false;
    public bool AutoUnrollTasks { get; set; } = false;

    // Sound Selection & Volume
    public double Volume { get; set; } = 0.8; // 0.0 to 1.0
    public string FocusStartSound { get; set; } = "Clock Tick";
    public string? FocusStartCustomFile { get; set; } = null;

    public string BreakStartSound { get; set; } = "Bell Ding";
    public string? BreakStartCustomFile { get; set; } = null;

    public string OvertimeSound { get; set; } = "Alert Pulse";
    public string? OvertimeCustomFile { get; set; } = null;

    // Ambient Soundscape (Optional User-Chosen Background Track)
    public bool AmbientSoundEnabled { get; set; } = false;
    public double AmbientSoundVolume { get; set; } = 0.6; // 0.0 to 1.0
    public bool AmbientAutoStartWithFlow { get; set; } = false;
    public string? AmbientCustomFile { get; set; } = null;

    // Motivational Text in Floating HUD
    public string MotivationText { get; set; } = "Stay in flow";

    // Workflow & Anti-Procrastination Features
    public bool PinTopTaskInFlow { get; set; } = true;
    public bool FirstBloodEnabled { get; set; } = false;
    public bool MicroCommitmentBarEnabled { get; set; } = true;
    public bool NonNeutralModeEnabled { get; set; } = false;

    public static readonly DateTime Gate2027Date = new(2027, 2, 6);

    private static readonly Regex DaysToTokenRegex = new(
        @"\{days_to:(\d{4}-\d{2}-\d{2})\}",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex HardcodedGateDaysRegex = new(
        @"\b\d+(?=\s+days?\s+(?:left\s+)?(?:till|until|to)\s+gate\b)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static string FormatMotivationalText(string? raw, DateTime? referenceDate = null)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return string.Empty;

        DateTime studyDate = StorageService.GetStudyDate(referenceDate);
        int daysLeft = Math.Max(0, (Gate2027Date.Date - studyDate).Days);

        string formatted = raw;

        if (formatted.Contains("{gate_days}", StringComparison.OrdinalIgnoreCase))
        {
            formatted = formatted.Replace("{gate_days}", daysLeft.ToString(CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase);
        }

        if (formatted.Contains("{days_to:", StringComparison.OrdinalIgnoreCase))
        {
            formatted = DaysToTokenRegex.Replace(formatted, match =>
            {
                if (DateTime.TryParseExact(match.Groups[1].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime target))
                {
                    int targetDays = Math.Max(0, (target.Date - studyDate).Days);
                    return targetDays.ToString(CultureInfo.InvariantCulture);
                }
                return match.Value;
            });
        }

        formatted = HardcodedGateDaysRegex.Replace(formatted, daysLeft.ToString(CultureInfo.InvariantCulture));

        return formatted;
    }
}
