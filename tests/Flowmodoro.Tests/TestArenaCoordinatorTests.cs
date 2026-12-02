using System;
using System.Collections.Generic;
using Flowmodoro.Models;
using Flowmodoro.Services;
using Xunit;

namespace Flowmodoro.Tests;

public class TestArenaCoordinatorTests
{
    [Fact]
    public void DateCalculations_TomorrowAndSundayCalculations_AreAccurate()
    {
        // Reference date: Wednesday, 2026-10-14
        var wednesday = new DateTime(2026, 10, 14);

        var tomorrow = TestArenaCoordinator.GetTomorrow(wednesday);
        Assert.Equal(new DateTime(2026, 10, 15), tomorrow);

        var thisSunday = TestArenaCoordinator.GetThisSunday(wednesday);
        Assert.Equal(new DateTime(2026, 10, 18), thisSunday);
        Assert.Equal(DayOfWeek.Sunday, thisSunday.DayOfWeek);

        var nextSunday = TestArenaCoordinator.GetNextSunday(wednesday);
        Assert.Equal(new DateTime(2026, 10, 25), nextSunday);
        Assert.Equal(DayOfWeek.Sunday, nextSunday.DayOfWeek);

        var nextMonday = TestArenaCoordinator.GetNextMonday(wednesday);
        Assert.Equal(new DateTime(2026, 10, 19), nextMonday);
        Assert.Equal(DayOfWeek.Monday, nextMonday.DayOfWeek);

        // When base date is Sunday, GetThisSunday returns next Sunday (7 days later)
        var sunday = new DateTime(2026, 10, 18);
        Assert.Equal(new DateTime(2026, 10, 25), TestArenaCoordinator.GetThisSunday(sunday));
    }

    [Fact]
    public void ShiftDate_PositiveAndNegativeDays_ShiftsCorrectly()
    {
        var baseDate = new DateTime(2026, 10, 20);
        Assert.Equal(new DateTime(2026, 10, 21), TestArenaCoordinator.ShiftDate(baseDate, 1));
        Assert.Equal(new DateTime(2026, 10, 19), TestArenaCoordinator.ShiftDate(baseDate, -1));
        Assert.Equal(new DateTime(2026, 10, 22), TestArenaCoordinator.ShiftDate(baseDate, 2));
    }

    [Fact]
    public void CombineDateAndTime_ClampsHoursAndMinutes_CombinesCleanly()
    {
        var date = new DateTime(2026, 10, 20);
        var combined = TestArenaCoordinator.CombineDateAndTime(date, 14, 30);
        Assert.Equal(new DateTime(2026, 10, 20, 14, 30, 0), combined);

        var clamped = TestArenaCoordinator.CombineDateAndTime(date, 28, 75);
        Assert.Equal(new DateTime(2026, 10, 20, 23, 59, 0), clamped);
    }

    [Fact]
    public void LockIn_FreezesTest_AndShelveThrowsInvalidOperation()
    {
        var test = new ScheduledTestItem
        {
            Title = "Algorithms Sectional Mock #1",
            ScheduledTime = DateTime.Today.AddHours(14),
            State = TestState.Scheduled
        };

        Assert.False(test.IsLockedIn);
        TestArenaCoordinator.LockIn(test);
        Assert.True(test.IsLockedIn);

        // Shelve cannot be called on a locked-in test
        Assert.Throws<InvalidOperationException>(() => TestArenaCoordinator.Shelve(test));
    }

    [Fact]
    public void BailOut_SetsStateToForfeited_MarksScoreAsPixie_AndDisablesReschedule()
    {
        var test = new ScheduledTestItem
        {
            Title = "Iron Oath Test #3",
            ScheduledTime = DateTime.Today.AddHours(10),
            IsLockedIn = true,
            State = TestState.Scheduled
        };

        var bailTime = new DateTime(2026, 10, 20, 11, 0, 0);
        TestArenaCoordinator.BailOut(test, bailTime);

        Assert.Equal(TestState.Forfeited, test.State);
        Assert.Equal(TestArenaCoordinator.PixieScore, test.Score);
        Assert.Equal(bailTime, test.CompletedAt);
        Assert.False(test.TestLaunched);
        Assert.False(test.PreFlightLaunched);
        Assert.True(TestArenaCoordinator.IsPixie(test));
        Assert.False(TestArenaCoordinator.CanReschedule(test));

        // Attempting 1-click reschedule on a forfeited test throws
        Assert.Throws<InvalidOperationException>(() => TestArenaCoordinator.RescheduleForTomorrow(test));
    }

    [Fact]
    public void Shelve_OnUnlockedTest_MarksAsShelved_AndAllowsReschedule()
    {
        var test = new ScheduledTestItem
        {
            Title = "Operating Systems Sectional Mock #2",
            ScheduledTime = DateTime.Today.AddHours(16),
            IsLockedIn = false,
            State = TestState.Scheduled
        };

        var shelveTime = new DateTime(2026, 10, 20, 15, 0, 0);
        TestArenaCoordinator.Shelve(test, shelveTime);

        Assert.Equal(TestState.Shelved, test.State);
        Assert.Equal(shelveTime, test.CompletedAt);
        Assert.False(TestArenaCoordinator.IsPixie(test));
        Assert.True(TestArenaCoordinator.CanReschedule(test));

        // Can reschedule for tomorrow
        var tomorrow = new DateTime(2026, 10, 21);
        TestArenaCoordinator.RescheduleForTomorrow(test, tomorrow);

        Assert.Equal(TestState.Scheduled, test.State);
        Assert.Null(test.Score);
        Assert.Null(test.CompletedAt);
        Assert.Equal(new DateTime(2026, 10, 21, 16, 0, 0), test.ScheduledTime);
        Assert.False(test.IsLockedIn);
    }

    [Theory]
    [InlineData("https://gateoverflow.in/quiz/?exam_id=1964", "", "https://gateoverflow.in/exam/1964")]
    [InlineData("https://gateoverflow.in/quiz/?exam_id=1964", "https://gateoverflow.in", "https://gateoverflow.in/exam/1964")]
    [InlineData("https://gateoverflow.in/exam/1964", null, "https://gateoverflow.in/exam/1964")]
    [InlineData("https://customportal.com/exam/101", "https://customportal.com/instructions", "https://customportal.com/instructions")]
    public void GetScoutPortalUrl_ResolvesCorrectly(string testUrl, string? portalUrl, string expectedScoutUrl)
    {
        var test = new ScheduledTestItem
        {
            Title = "Test Item",
            TestUrl = testUrl,
            PortalUrl = portalUrl ?? string.Empty
        };

        string actual = TestArenaCoordinator.GetScoutPortalUrl(test);
        Assert.Equal(expectedScoutUrl, actual);
    }

    [Theory]
    [InlineData("https://gateoverflow.in/quiz/?exam_id=1964", "⚡ GateOverflow #1964")]
    [InlineData("https://gateoverflow.in/some-other-path", "⚡ GateOverflow Quiz")]
    [InlineData("https://www.madeeasyprime.com/tests", "🔗 madeeasyprime.com")]
    [InlineData("", "🔗 Test Link")]
    public void FormatPortalDisplay_FormatsExpectedBadges(string url, string expectedBadge)
    {
        string badge = TestArenaCoordinator.FormatPortalDisplay(url);
        Assert.Equal(expectedBadge, badge);
    }

    [Fact]
    public void StatsChartCalculator_CalculateTrendScale_RoundsToHoursWithHeadroom()
    {
        // For ~33 mins (< 1h), clamp to 1h then +1h headroom = 2h (7,200,000ms)
        var scale1 = StatsChartCalculator.CalculateTrendScale(2_000_000);
        Assert.Equal(7_200_000, scale1.MaxFocusMs);
        Assert.Equal(4, scale1.Divisions);
        Assert.Equal(1_800_000, scale1.StepMs);

        // For 4,500,000 (1h 15m), rounds to 2h (7,200,000ms)
        var scale2 = StatsChartCalculator.CalculateTrendScale(4_500_000);
        Assert.Equal(7_200_000, scale2.MaxFocusMs);
        Assert.Equal(1_800_000, scale2.StepMs);

        // For 7,500,000 (2h 5m), rounds to 3h (10,800,000ms)
        var scale3 = StatsChartCalculator.CalculateTrendScale(7_500_000);
        Assert.Equal(10_800_000, scale3.MaxFocusMs);
        Assert.Equal(2_700_000, scale3.StepMs);
    }

    [Fact]
    public void HabitsTodosCoordinator_CalculateDailyStreak_HandlesContinuousAndGaps()
    {
        var studyDate = new DateTime(2026, 10, 15);
        var stats = new Dictionary<string, DailyStats>
        {
            ["2026-10-15"] = new() { Date = "2026-10-15", FocusMs = 3_600_000 },
            ["2026-10-14"] = new() { Date = "2026-10-14", FocusMs = 5_000_000 },
            ["2026-10-13"] = new() { Date = "2026-10-13", FocusMs = 2_000_000 },
            // Gap on 2026-10-12
            ["2026-10-11"] = new() { Date = "2026-10-11", FocusMs = 4_000_000 },
        };

        int streak = HabitsTodosCoordinator.CalculateDailyStreak(stats, studyDate);
        Assert.Equal(3, streak); // 15, 14, 13

        // When today (15) has 0 focus yet, streak from yesterday (14, 13) is 2
        stats["2026-10-15"]!.FocusMs = 0;
        int streakPendingToday = HabitsTodosCoordinator.CalculateDailyStreak(stats, studyDate);
        Assert.Equal(2, streakPendingToday);
    }

    [Theory]
    [InlineData("  Revise   Computer Networks  \t\n", "Revise Computer Networks")]
    [InlineData("", "")]
    [InlineData("   ", "")]
    public void HabitsTodosCoordinator_SanitizeTitle_CleansWhitespace(string input, string expected)
    {
        Assert.Equal(expected, HabitsTodosCoordinator.SanitizeTitle(input));
    }

    [Fact]
    public void StatsChartCalculator_NormalizeTrendPoints_MapsLinearlyAndClamps()
    {
        var values = new List<long> { 0, 1_800_000, 3_600_000 };
        double canvasWidth = 200;
        double canvasHeight = 100;
        long maxScale = 3_600_000;

        var points = StatsChartCalculator.NormalizeTrendPoints(values, canvasWidth, canvasHeight, maxScale);

        Assert.Equal(3, points.Count);
        // First point: x=0, y=canvasHeight (0 focus)
        Assert.Equal(0, points[0].X);
        Assert.Equal(100, points[0].Y);

        // Middle point: x=100, y=50 (half focus)
        Assert.Equal(100, points[1].X);
        Assert.Equal(50, points[1].Y);

        // Last point: x=200, y=0 (max focus)
        Assert.Equal(200, points[2].X);
        Assert.Equal(0, points[2].Y);

        // Empty/null input returns empty list
        Assert.Empty(StatsChartCalculator.NormalizeTrendPoints(null!, 200, 100, maxScale));
        Assert.Empty(StatsChartCalculator.NormalizeTrendPoints(new List<long>(), 200, 100, maxScale));
    }

    [Fact]
    public void TestArenaCoordinator_RescheduleForDate_ResetsTestStateAndClearsScore()
    {
        var test = new ScheduledTestItem
        {
            Title = "Algorithms Sectional",
            ScheduledTime = DateTime.Today.AddHours(10),
            State = TestState.Completed,
            Score = "24/25",
            CompletedAt = DateTime.UtcNow,
            IsLockedIn = true,
            TestLaunched = true,
            PreFlightLaunched = true
        };

        var targetTime = DateTime.Today.AddDays(3).AddHours(14);
        TestArenaCoordinator.RescheduleForDate(test, targetTime);

        Assert.Equal(targetTime, test.ScheduledTime);
        Assert.Equal(TestState.Scheduled, test.State);
        Assert.Null(test.Score);
        Assert.Null(test.CompletedAt);
        Assert.False(test.IsLockedIn);
        Assert.False(test.TestLaunched);
        Assert.False(test.PreFlightLaunched);
    }

    [Fact]
    public void TestArenaCoordinator_HasPdfResult_ValidatesFileExistence()
    {
        var test = new ScheduledTestItem
        {
            Title = "Test with PDF",
            ResultPdfPath = null
        };
        Assert.False(TestArenaCoordinator.HasPdfResult(test));

        test.ResultPdfPath = @"C:\NonExistent\Scorecard_9999.pdf";
        Assert.False(TestArenaCoordinator.HasPdfResult(test));

        string tempPdf = System.IO.Path.GetTempFileName();
        try
        {
            test.ResultPdfPath = tempPdf;
            Assert.True(TestArenaCoordinator.HasPdfResult(test));
        }
        finally
        {
            try { System.IO.File.Delete(tempPdf); } catch { }
        }
    }

    [Fact]
    public void HabitsTodosCoordinator_ToggleTodoAndRollover_DelegateCorrectly()
    {
        string tempDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "HabitsTodosTest_" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(tempDir);
        try
        {
            var storage = new StorageService(tempDir);
            storage.AddTodo("Daily Math Drill");
            var todo = storage.Data.Todos[0];
            Assert.False(todo.IsCompleted);

            bool toggled = HabitsTodosCoordinator.ToggleTodo(storage, todo.Id);
            Assert.True(toggled);
            Assert.True(storage.Data.Todos[0].IsCompleted);

            // Test rollover delegation doesn't throw
            HabitsTodosCoordinator.CheckAndPerformRollover(storage);
        }
        finally
        {
            try { System.IO.Directory.Delete(tempDir, true); } catch { }
        }
    }
}
