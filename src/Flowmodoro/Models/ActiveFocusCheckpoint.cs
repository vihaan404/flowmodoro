using System;

namespace Flowmodoro.Models;

public class ActiveFocusCheckpoint
{
    public Guid SessionId { get; set; }
    public long FocusDurationMs { get; set; }
    public DateTime StartedUtc { get; set; }
    public DateTime UpdatedUtc { get; set; }
    public string StudyDateKey { get; set; } = string.Empty;
    public double Ratio { get; set; } = 5.0;
    public string? ActiveScheduledTestId { get; set; }
}
