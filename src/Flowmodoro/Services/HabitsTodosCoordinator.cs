using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Flowmodoro.Models;

namespace Flowmodoro.Services;

/// <summary>
/// Headless coordinator for habits and todos:
/// Title sanitization, daily rollover synchronization, and active study streak math.
/// Pure C# domain logic with zero UI dependencies.
/// </summary>
public static class HabitsTodosCoordinator
{
    public static string SanitizeTitle(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return string.Empty;
        string cleaned = input.Trim();
        cleaned = Regex.Replace(cleaned, @"\s+", " ");
        return cleaned;
    }

    public static int CalculateDailyStreak(
        IReadOnlyDictionary<string, DailyStats>? dailyStats,
        DateTime asOfDate)
    {
        if (dailyStats == null || dailyStats.Count == 0) return 0;

        int streak = 0;
        string todayKey = asOfDate.ToString("yyyy-MM-dd");

        bool todayActive = dailyStats.TryGetValue(todayKey, out var todayStat) && todayStat.FocusMs > 0;
        DateTime checkDate;

        if (todayActive)
        {
            streak++;
            checkDate = asOfDate.AddDays(-1);
        }
        else
        {
            // If today not yet active, streak can still be alive from yesterday
            checkDate = asOfDate.AddDays(-1);
        }

        while (true)
        {
            string key = checkDate.ToString("yyyy-MM-dd");
            if (dailyStats.TryGetValue(key, out var stat) && stat.FocusMs > 0)
            {
                streak++;
                checkDate = checkDate.AddDays(-1);
            }
            else
            {
                break;
            }
        }

        return streak;
    }

    internal static bool AddTask(StorageService storage, TimerEngine engine, string rawTitle, bool startFocus,
        bool tomorrow = false)
    {
        string title = SanitizeTitle(rawTitle);
        if (title.Length == 0) return false;

        string? dateKey = tomorrow ? StorageService.GetTomorrowStudyDateKey() : null;
        var task = storage.AddTodo(title, overrideDateKey: dateKey);
        if (startFocus && !tomorrow)
            PinTask(storage, engine, task.Id, task.DateKey, startFocus: true);

        return true;
    }

    internal static void PinTask(StorageService storage, TimerEngine engine, string id, string dateKey, bool startFocus)
    {
        if (storage.PinTodoToTop(id, dateKey) && startFocus && engine.CurrentState != TimerState.Focus)
            engine.StartFocus();
    }

    internal static void MoveTask(StorageService storage, string id, int offset, bool tomorrow = false)
    {
        var tasks = tomorrow ? storage.GetTomorrowTodos() : storage.GetTodayTodos();
        int from = tasks.FindIndex(task => task.Id == id);
        if (from < 0) return;

        int to = Math.Clamp(from + offset, 0, tasks.Count - 1);
        if (from == to) return;

        var task = tasks[from];
        tasks.RemoveAt(from);
        tasks.Insert(to, task);
        storage.ReorderTodos(tasks.Select(item => item.Id).ToList(), task.DateKey);
    }

    public static bool ToggleTodo(StorageService storage, string id)
    {
        if (storage == null) throw new ArgumentNullException(nameof(storage));
        return storage.ToggleTodo(id);
    }

    public static void CheckAndPerformRollover(StorageService storage, string? overrideDateKey = null)
    {
        if (storage == null) throw new ArgumentNullException(nameof(storage));
        storage.CheckAndPerformTodoRollover(overrideDateKey);
    }
}
