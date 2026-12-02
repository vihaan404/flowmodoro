using System;

namespace Flowmodoro.Models;

public enum TestState
{
    Scheduled,
    PreFlight,
    Active,
    Completed,
    Breached,
    Missed,
    Shelved,
    Forfeited
}

public class ScheduledTestItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; } = string.Empty;
    public string TestUrl { get; set; } = string.Empty;
    public string PortalUrl { get; set; } = string.Empty;
    public DateTime ScheduledTime { get; set; }

    public TestState State { get; set; } = TestState.Scheduled;
    public bool PreFlightLaunched { get; set; } = false;
    public bool TestLaunched { get; set; } = false;
    public bool IsLockedIn { get; set; } = false;

    // Results / Debrief
    public string? Score { get; set; }
    public string? Notes { get; set; }
    public string? ResultPdfPath { get; set; }
    public long ActualFocusDurationMs { get; set; }
    public DateTime? CompletedAt { get; set; }
}
