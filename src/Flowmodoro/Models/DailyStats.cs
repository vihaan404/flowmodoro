using System;

namespace Flowmodoro.Models;

public class DailyStats
{
    public string Date { get; set; } = string.Empty; // Format: "yyyy-MM-dd"
    public long FocusMs { get; set; }
    public long BreakMs { get; set; }
    public long DriftMs { get; set; }
    public bool FirstBloodUnlocked { get; set; } = false;
    public long FirstBloodBonusMs { get; set; } = 0;
    public string? FirstBloodUnlockedAtLocal { get; set; } = null; // Format: "HH:mm"
    public string? FirstFocusStartLocal { get; set; } = null; // Format: "HH:mm"

    internal DailyStats Copy() => (DailyStats)MemberwiseClone();

    public long TotalWorkAndBreakMs => FocusMs + BreakMs;

    public double EfficiencyPercent
    {
        get
        {
            if (TotalWorkAndBreakMs == 0) return 0;
            return Math.Round((double)FocusMs / TotalWorkAndBreakMs * 100, 1);
        }
    }

    public string FormattedDate
    {
        get
        {
            if (DateTime.TryParse(Date, out DateTime dt))
            {
                return dt.ToString("ddd, MMM dd");
            }
            return Date;
        }
    }

    public string FormattedFocus => FormatTime(FocusMs);
    public string FormattedBreak => FormatTime(BreakMs);
    public string FormattedDrift => DriftMs > 0 ? FormatTime(DriftMs) : "0m";

    private static string FormatTime(long ms)
    {
        TimeSpan ts = TimeSpan.FromMilliseconds(ms);
        if (ts.TotalHours >= 1)
        {
            return $"{(int)ts.TotalHours}h {ts.Minutes}m";
        }
        return $"{ts.Minutes}m {ts.Seconds}s";
    }
}
