using System;
using System.IO;
using System.Text.RegularExpressions;
using Flowmodoro.Models;

namespace Flowmodoro.Services;

/// <summary>
/// Headless domain coordinator for Test Arena operations:
/// Date calculations, lock-in/Iron Oath freeze, bail-out ('What a Pixie') rules,
/// scouting links, and PDF result resolution.
/// Pure C# domain logic with zero UI or Dispatcher dependencies.
/// </summary>
public static class TestArenaCoordinator
{
    public const string PixieScore = "What a Pixie";

    // --- Date & Schedule Calculations ---

    public static DateTime GetToday(DateTime? asOf = null) => (asOf ?? DateTime.Today).Date;

    public static DateTime GetTomorrow(DateTime? asOf = null) => (asOf ?? DateTime.Today).Date.AddDays(1);

    public static DateTime GetThisSunday(DateTime? asOf = null)
    {
        DateTime baseDate = (asOf ?? DateTime.Today).Date;
        int daysUntilSunday = ((int)DayOfWeek.Sunday - (int)baseDate.DayOfWeek + 7) % 7;
        if (daysUntilSunday == 0) daysUntilSunday = 7;
        return baseDate.AddDays(daysUntilSunday);
    }

    public static DateTime GetNextSunday(DateTime? asOf = null)
    {
        return GetThisSunday(asOf).AddDays(7);
    }

    public static DateTime GetNextMonday(DateTime? asOf = null)
    {
        DateTime baseDate = (asOf ?? DateTime.Today).Date;
        int daysUntilMonday = ((int)DayOfWeek.Monday - (int)baseDate.DayOfWeek + 7) % 7;
        if (daysUntilMonday == 0) daysUntilMonday = 7;
        return baseDate.AddDays(daysUntilMonday);
    }

    public static DateTime ShiftDate(DateTime date, int days) => date.AddDays(days);

    public static DateTime CombineDateAndTime(DateTime date, int hour, int minute)
    {
        hour = Math.Clamp(hour, 0, 23);
        minute = Math.Clamp(minute, 0, 59);
        return new DateTime(date.Year, date.Month, date.Day, hour, minute, 0);
    }

    // --- Lock-In (Iron Oath) & Bail-Out Rules ---

    public static void LockIn(ScheduledTestItem test)
    {
        if (test == null) throw new ArgumentNullException(nameof(test));
        test.IsLockedIn = true;
    }

    public static void BailOut(ScheduledTestItem test, DateTime? bailTime = null)
    {
        if (test == null) throw new ArgumentNullException(nameof(test));
        test.State = TestState.Forfeited;
        test.Score = PixieScore;
        test.CompletedAt = bailTime ?? DateTime.Now;
        test.TestLaunched = false;
        test.PreFlightLaunched = false;
    }

    public static void Shelve(ScheduledTestItem test, DateTime? shelveTime = null)
    {
        if (test == null) throw new ArgumentNullException(nameof(test));
        if (test.IsLockedIn)
        {
            throw new InvalidOperationException("Cannot shelve a locked-in test. Must honor Iron Oath or bail out.");
        }
        test.State = TestState.Shelved;
        test.CompletedAt = shelveTime ?? DateTime.Now;
        test.TestLaunched = false;
        test.PreFlightLaunched = false;
    }

    public static bool IsPixie(ScheduledTestItem test)
    {
        if (test == null) return false;
        return test.State == TestState.Forfeited || string.Equals(test.Score, PixieScore, StringComparison.OrdinalIgnoreCase);
    }

    public static bool CanReschedule(ScheduledTestItem test)
    {
        if (test == null) return false;
        return !IsPixie(test);
    }

    public static void RescheduleForTomorrow(ScheduledTestItem test, DateTime? tomorrowDate = null)
    {
        if (test == null) throw new ArgumentNullException(nameof(test));
        if (!CanReschedule(test))
        {
            throw new InvalidOperationException("Cannot 1-click reschedule a forfeited test.");
        }

        DateTime baseDate = tomorrowDate ?? GetTomorrow();
        test.ScheduledTime = new DateTime(baseDate.Year, baseDate.Month, baseDate.Day, test.ScheduledTime.Hour, test.ScheduledTime.Minute, 0);
        test.State = TestState.Scheduled;
        test.Score = null;
        test.CompletedAt = null;
        test.TestLaunched = false;
        test.PreFlightLaunched = false;
        test.IsLockedIn = false;
    }

    public static void RescheduleForDate(ScheduledTestItem test, DateTime targetDateTime)
    {
        if (test == null) throw new ArgumentNullException(nameof(test));
        test.ScheduledTime = targetDateTime;
        test.State = TestState.Scheduled;
        test.Score = null;
        test.CompletedAt = null;
        test.TestLaunched = false;
        test.PreFlightLaunched = false;
        test.IsLockedIn = false;
    }

    // --- Scouting URLs & Display Badges ---

    public static string GetScoutPortalUrl(ScheduledTestItem test)
    {
        if (test == null) return string.Empty;
        string scoutUrl = !string.IsNullOrWhiteSpace(test.PortalUrl) ? test.PortalUrl.Trim() : (test.TestUrl ?? string.Empty).Trim();
        if (!string.IsNullOrWhiteSpace(test.TestUrl))
        {
            var match = Regex.Match(test.TestUrl, @"(?:exam_id=|/exam/)(\d+)", RegexOptions.IgnoreCase);
            if (match.Success)
            {
                string examId = match.Groups[1].Value;
                if (string.IsNullOrWhiteSpace(test.PortalUrl) ||
                    test.PortalUrl.TrimEnd('/') == "https://gateoverflow.in" ||
                    test.PortalUrl.TrimEnd('/') == "http://gateoverflow.in")
                {
                    scoutUrl = $"https://gateoverflow.in/exam/{examId}";
                }
            }
        }
        return scoutUrl;
    }

    public static string FormatPortalDisplay(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return "🔗 Test Link";

        var m = Regex.Match(url, @"(?:exam_id=|/exam/)(\d+)", RegexOptions.IgnoreCase);
        if (m.Success)
        {
            return $"⚡ GateOverflow #{m.Groups[1].Value}";
        }

        if (url.IndexOf("gateoverflow.in", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return "⚡ GateOverflow Quiz";
        }

        if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            string host = uri.Host.Replace("www.", "");
            return $"🔗 {host}";
        }

        return "🔗 Online Quiz";
    }

    // --- PDF Results ---

    public static bool HasPdfResult(ScheduledTestItem test)
    {
        if (test == null || string.IsNullOrWhiteSpace(test.ResultPdfPath)) return false;
        return File.Exists(test.ResultPdfPath);
    }
}
