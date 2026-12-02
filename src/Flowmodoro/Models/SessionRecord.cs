using System;
using System.Text.Json.Serialization;

namespace Flowmodoro.Models;

public class SessionRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? StudyDateKey { get; set; }
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public long FocusDurationMs { get; set; }
    public long BreakDurationMs { get; set; }
    public long DriftDurationMs { get; set; }
    public double Ratio { get; set; } = 5.0;

    public string FormattedDate => Timestamp.ToLocalTime().ToString("MMM dd, yyyy HH:mm");
    public string FormattedFocus => FormatDuration(FocusDurationMs);
    public string FormattedBreak => FormatDuration(BreakDurationMs);
    public string FormattedDrift => DriftDurationMs > 0 ? FormatDuration(DriftDurationMs) : "-";

    public double Efficiency
    {
        get
        {
            long total = FocusDurationMs + BreakDurationMs;
            return total > 0 ? Math.Round((double)FocusDurationMs / total * 100, 1) : 0;
        }
    }

    private static string FormatDuration(long ms)
    {
        TimeSpan ts = TimeSpan.FromMilliseconds(ms);
        if (ts.TotalHours >= 1)
        {
            return $"{(int)ts.TotalHours}h {ts.Minutes}m {ts.Seconds}s";
        }
        return $"{ts.Minutes}m {ts.Seconds}s";
    }
}
