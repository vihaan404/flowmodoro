using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Flowmodoro.Models;
using Flowmodoro.Views;

namespace Flowmodoro.Services;

public static class VisualSnapshotService
{
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AttachConsole(int dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AllocConsole();

    private const int ATTACH_PARENT_PROCESS = -1;

    public static string DefaultScreenshotsDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Flowmodoro", "Screenshots");

    public static void AttachToConsole()
    {
        if (!AttachConsole(ATTACH_PARENT_PROCESS))
        {
            AllocConsole();
        }
    }

    public static int PurgeExpiredSnapshots(string directory, TimeSpan maxAge)
    {
        if (!Directory.Exists(directory)) return 0;

        int purged = 0;
        try
        {
            var cutoff = DateTime.UtcNow - maxAge;
            var dirInfo = new DirectoryInfo(directory);
            foreach (var file in dirInfo.GetFiles("*.png"))
            {
                if (file.LastWriteTimeUtc < cutoff)
                {
                    try
                    {
                        file.Delete();
                        purged++;
                    }
                    catch { }
                }
            }
            if (purged > 0)
            {
                Console.WriteLine($"[Snapshot Engine] Purged {purged} expired screenshot(s) (> {maxAge.TotalHours:0}h old).");
            }
        }
        catch { }

        return purged;
    }

    public static List<string> Execute(string[]? args = null)
    {
        AttachToConsole();
        var sw = Stopwatch.StartNew();

        string targetDir = DefaultScreenshotsDirectory;
        if (args != null)
        {
            for (int i = 0; i < args.Length; i++)
            {
                if ((args[i] == "--snapshot-all" || args[i] == "-s") && i + 1 < args.Length && !args[i + 1].StartsWith("-"))
                {
                    targetDir = args[i + 1];
                    break;
                }
            }
        }

        Directory.CreateDirectory(targetDir);
        PurgeExpiredSnapshots(targetDir, TimeSpan.FromHours(24));

        Console.WriteLine("[Flowmodoro Visual Snapshot Suite] High-DPI 2.0x (192 DPI)");
        Console.WriteLine($"Destination: {targetDir}");

        var generatedFiles = new List<string>();

        if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA)
        {
            generatedFiles = GenerateSuite(targetDir);
        }
        else
        {
            Exception? error = null;
            var thread = new Thread(() =>
            {
                try
                {
                    generatedFiles = GenerateSuite(targetDir);
                }
                catch (Exception ex)
                {
                    error = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();

            if (error != null)
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"[Snapshot Engine Error] {error.Message}");
                Console.ResetColor();
                throw error;
            }
        }

        sw.Stop();
        Console.WriteLine($"Successfully generated {generatedFiles.Count} visual snapshots in {sw.ElapsedMilliseconds / 1000.0:F1}s.");
        return generatedFiles;
    }

    public static List<string> ExecuteReadmeAssets(string[]? args = null)
    {
        string targetDir = Path.Combine(Environment.CurrentDirectory, "docs", "assets");
        if (args != null)
        {
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--snapshot-readme" && i + 1 < args.Length && !args[i + 1].StartsWith("-"))
                {
                    targetDir = args[i + 1];
                    break;
                }
            }
        }

        Directory.CreateDirectory(targetDir);
        var results = new List<string>();
        string tempStorageDir = Path.Combine(Path.GetTempPath(), "Flowmodoro_ReadmeShowcase_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempStorageDir);

        try
        {
            var storage = new StorageService(tempStorageDir);
            SeedCleanReadmeShowcaseData(storage);

            var engine = new TimerEngine(storage);
            var notifications = new NotificationService(storage.Settings);

            // 1. Clean Floating HUD — Flow State (38:15, pinned task, Alt+X button)
            var hud = new HudWindow(engine, storage, notifications, () => { });
            hud.WindowStartupLocation = WindowStartupLocation.Manual;
            hud.Left = -32000;
            hud.Top = -32000;
            hud.Show();
            hud.Opacity = 1.0;

            engine.StartFocus();
            engine.SimulateFocusForTesting(38 * 60 * 1000 + 15 * 1000);
            hud.ExamDrawers.ExamPromptDrawer.Visibility = Visibility.Collapsed;
            hud.RefreshSettings();
            hud.UpdateLayout();

            int hudWidth = (int)Math.Ceiling(Math.Max(460, hud.ActualWidth));
            int hudFlowHeight = (int)Math.Ceiling(Math.Max(190, hud.ActualHeight));
            string hudFlowPath = Path.Combine(targetDir, "hud-flow.png");
            RenderWindowToPng(hud, hudWidth, hudFlowHeight, hudFlowPath);
            results.Add(hudFlowPath);

            // 2. HUD with Inline Task Drawer Unrolled
            hud.TaskDrawer.SetOpen(true, animate: false);
            hud.UpdateLayout();
            string hudTasksPath = Path.Combine(targetDir, "hud-tasks.png");
            RenderWindowToPng(hud, hudWidth, (int)Math.Ceiling(hud.ActualHeight), hudTasksPath);
            results.Add(hudTasksPath);
            hud.TaskDrawer.SetOpen(false, animate: false);

            // 3. Dashboard Hero (Clean 2-tab Minimal Mode, edge-to-edge framing)
            engine.Reset();
            var dashboard = new DashboardWindow(storage, engine, hud);
            dashboard.WindowStartupLocation = WindowStartupLocation.Manual;
            dashboard.Left = -32000;
            dashboard.Top = -32000;
            dashboard.Width = 1040;
            dashboard.Height = 920;
            dashboard.Show();
            dashboard.RefreshData();
            dashboard.UpdateLayout();

            string dashHeroPath = Path.Combine(targetDir, "dashboard-hero.png");
            RenderWindowToPng(dashboard, (int)Math.Ceiling(dashboard.ActualWidth), (int)Math.Ceiling(dashboard.ActualHeight), dashHeroPath);
            results.Add(dashHeroPath);

            // 4. Settings Chapter 0 — Features & Modules (clean framing through end of Chapter i.)
            dashboard.Height = 760;
            dashboard.TabSettings.IsChecked = true;
            dashboard.SettingsView.ScrollToTop();
            dashboard.UpdateLayout();
            string settingsModulesPath = Path.Combine(targetDir, "settings-modules.png");
            RenderWindowToPng(dashboard, 1040, 760, settingsModulesPath);
            results.Add(settingsModulesPath);

            // 5. Compact Ghost Pill (perfectly centered)
            storage.Settings.GhostModeEnabled = true;
            storage.Settings.IdleOpacity = 1.0;
            storage.Settings.MicroCommitmentBarEnabled = true;
            engine.StartFocus();
            engine.SimulateFocusForTesting(3 * 60 * 1000 + 5 * 1000);
            var ghostHud = new HudWindow(engine, storage, notifications, () => { });
            ghostHud.WindowStartupLocation = WindowStartupLocation.Manual;
            ghostHud.Left = -32000;
            ghostHud.Top = -32000;
            ghostHud.Show();
            ghostHud.ExamDrawers.ExamPromptDrawer.Visibility = Visibility.Collapsed;
            ghostHud.RefreshSettings();
            ghostHud.UpdateLayout();
            string hudGhostPath = Path.Combine(targetDir, "hud-ghost.png");
            RenderWindowToPng(ghostHud, hudWidth, (int)Math.Ceiling(Math.Max(110, ghostHud.ActualHeight)), hudGhostPath);
            results.Add(hudGhostPath);

            ghostHud.Cleanup();
            ghostHud.Close();
            dashboard.ForceClose();
            hud.Cleanup();
            hud.Close();
        }
        finally
        {
            if (Directory.Exists(tempStorageDir))
            {
                try { Directory.Delete(tempStorageDir, true); } catch { }
            }
        }

        Console.WriteLine($"Generated {results.Count} README assets in {targetDir}");
        return results;
    }

    private static void SeedCleanReadmeShowcaseData(StorageService storage)
    {
        DateTime nowLocal = DateTime.Now;
        DateTime studyDate = StorageService.GetStudyDate(nowLocal);
        string todayKey = StorageService.GetStudyDateKey(nowLocal);

        storage.Settings.GhostModeEnabled = false;
        storage.Settings.PlaySound = false;
        storage.Settings.ShowToast = false;
        storage.Settings.VaultEnabled = false;
        storage.Settings.DriftTrackingEnabled = false;
        storage.Settings.AggressiveDriftAlertEnabled = false;
        storage.Settings.TestArenaEnabled = false;
        storage.Settings.StartWithWindows = false;
        storage.Settings.FirstBloodEnabled = false;
        storage.Settings.MicroCommitmentBarEnabled = true;
        storage.Settings.PinTopTaskInFlow = true;
        storage.Settings.MotivationText = "Stay in flow";
        storage.SaveSettings();

        // Today's deep work blocks (3 clean sessions totaling 4h 25m + 52m earned rest)
        storage.Data.DailyStats[todayKey] = new DailyStats
        {
            Date = todayKey,
            FocusMs = (4 * 60 + 25) * 60_000L,
            BreakMs = 52 * 60_000L,
            DriftMs = 0,
            FirstFocusStartLocal = "09:10"
        };
        var baseStart = studyDate.AddHours(9).AddMinutes(10).ToUniversalTime();
        storage.Data.Sessions.Add(new SessionRecord
        {
            StudyDateKey = todayKey,
            Timestamp = baseStart.AddMinutes(95),
            FocusDurationMs = 95 * 60_000L,
            BreakDurationMs = 19 * 60_000L,
            Ratio = 5.0
        });
        storage.Data.Sessions.Add(new SessionRecord
        {
            StudyDateKey = todayKey,
            Timestamp = baseStart.AddMinutes(210),
            FocusDurationMs = 85 * 60_000L,
            BreakDurationMs = 17 * 60_000L,
            Ratio = 5.0
        });
        storage.Data.Sessions.Add(new SessionRecord
        {
            StudyDateKey = todayKey,
            Timestamp = baseStart.AddMinutes(315),
            FocusDurationMs = 85 * 60_000L,
            BreakDurationMs = 16 * 60_000L,
            Ratio = 5.0
        });

        // Smooth, realistic 14-day Focus Trajectory
        int[] dailyMins = { 215, 240, 185, 290, 260, 145, 250, 310, 275, 220, 295, 245, 190, 265 };
        for (int i = 1; i <= dailyMins.Length; i++)
        {
            DateTime pastDate = studyDate.AddDays(-i);
            long focusMs = dailyMins[i - 1] * 60_000L;
            string dateKey = pastDate.ToString("yyyy-MM-dd");
            storage.Data.DailyStats[dateKey] = new DailyStats
            {
                Date = dateKey,
                FocusMs = focusMs,
                BreakMs = focusMs / 5,
                DriftMs = 0
            };
        }

        // Universal, clean daily tasks (one completed to show tactile strikethrough)
        var t1 = storage.AddTodo("Review lecture notes & outline key takeaways");
        storage.ToggleTodo(t1.Id);
        storage.AddTodo("Write architecture draft & API specs");
        storage.AddTodo("Finish chapter 4 problem set");
        storage.AddTodo("Clean up open pull requests");

        // Universal recurring daily habits
        storage.Data.RecurringTodos.Add(new RecurringTodoTemplate
        {
            Text = "Morning deep work block · 60m",
            IsActive = true
        });
        storage.Data.RecurringTodos.Add(new RecurringTodoTemplate
        {
            Text = "Read 20 pages without distractions",
            IsActive = true
        });

        storage.SaveData();
    }

    public static List<string> GenerateSuite(string targetDir)
    {
        var results = new List<string>();
        string tempStorageDir = Path.Combine(Path.GetTempPath(), "Flowmodoro_Showcase_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempStorageDir);

        try
        {
            var storage = new StorageService(tempStorageDir);
            SeedShowcaseData(storage);

            var engine = new TimerEngine(storage);
            var notifications = new NotificationService(storage.Settings);

            // 1. RENDER HUD SUITE
            var hud = new HudWindow(engine, storage, notifications, () => { });
            hud.WindowStartupLocation = WindowStartupLocation.Manual;
            hud.Left = -32000;
            hud.Top = -32000;
            hud.Show();
            hud.Opacity = 1.0;
            hud.UpdateLayout();

            int hudWidth = (int)Math.Max(460, hud.ActualWidth);
            int hudHeight = (int)Math.Max(170, hud.ActualHeight);

            // 1a. HUD Idle
            string hudIdle = Path.Combine(targetDir, "hud_idle.png");
            RenderWindowToPng(hud, hudWidth, hudHeight, hudIdle);
            results.Add(hudIdle);
            Console.WriteLine($"  [1/9] HUD Idle                 -> {hudIdle}");

            // 1b. HUD Flow (Endless Mode: 38m 15s)
            engine.StartFocus();
            engine.SimulateFocusForTesting(38 * 60 * 1000 + 15 * 1000);
            hud.UpdateLayout();
            string hudFlow = Path.Combine(targetDir, "hud_flow.png");
            RenderWindowToPng(hud, hudWidth, hudHeight, hudFlow);
            results.Add(hudFlow);
            Console.WriteLine($"  [2/9] HUD Flow (Endless)       -> {hudFlow}");

            // 1c. HUD Break
            engine.TakeBreak();
            hud.UpdateLayout();
            string hudBreak = Path.Combine(targetDir, "hud_break.png");
            RenderWindowToPng(hud, hudWidth, hudHeight, hudBreak);
            results.Add(hudBreak);
            Console.WriteLine($"  [3/9] HUD Break                -> {hudBreak}");

            // 1d. HUD Drift Hostage (Overtime escalated to 1.3x)
            engine.SimulateDriftForTesting(360_000);
            hud.UpdateLayout();
            string hudHostage = Path.Combine(targetDir, "hud_drift_hostage.png");
            RenderWindowToPng(hud, (int)(hudWidth * 1.35), (int)(hudHeight * 1.35), hudHostage);
            results.Add(hudHostage);
            Console.WriteLine($"  [4/9] HUD Hostage Drift        -> {hudHostage}");

            // 2. RENDER DASHBOARD SUITE
            var dashboard = new DashboardWindow(storage, engine, hud);
            dashboard.WindowStartupLocation = WindowStartupLocation.Manual;
            dashboard.Left = -32000;
            dashboard.Top = -32000;
            dashboard.Width = 1020;
            dashboard.Height = 920;
            dashboard.Show();
            dashboard.RefreshData();
            dashboard.UpdateLayout();

            int dashWidth = (int)Math.Max(1000, dashboard.ActualWidth);
            int dashHeight = (int)Math.Max(900, dashboard.ActualHeight);

            // 2a. Dashboard Frontpage (Stats & History)
            string dashStats = Path.Combine(targetDir, "dashboard_stats.png");
            RenderWindowToPng(dashboard, dashWidth, dashHeight, dashStats);
            results.Add(dashStats);
            Console.WriteLine($"  [5/9] Dashboard Frontpage      -> {dashStats}");

            // 2a-2. Dashboard Tomorrow Battle Roll
            dashboard.HistoryViewControl.SelectTomorrowTodos();
            dashboard.UpdateLayout();
            string dashTomorrow = Path.Combine(targetDir, "dashboard_stats_tomorrow.png");
            RenderWindowToPng(dashboard, dashWidth, dashHeight, dashTomorrow);
            results.Add(dashTomorrow);
            Console.WriteLine($"  [*]   Dashboard Tomorrow Roll  -> {dashTomorrow}");
            dashboard.HistoryViewControl.SelectTodayTodos();
            dashboard.UpdateLayout();

            // 2b. Dashboard Trim Focus Flyout
            dashboard.PanelTrimFocus.Visibility = Visibility.Visible;
            dashboard.TxtTrimMinutes.Text = "45";
            dashboard.TxtTrimPreview.Text = "Preview: 4h 15m \u2794 3h 30m (-45m)";
            dashboard.UpdateLayout();
            string dashTrim = Path.Combine(targetDir, "dashboard_trim_focus.png");
            RenderWindowToPng(dashboard, dashWidth, dashHeight, dashTrim);
            results.Add(dashTrim);
            Console.WriteLine($"  [6/9] Dashboard Trim Focus     -> {dashTrim}");

            // 2c. Dashboard Test Arena (Default Action-First View: Upcoming Battle Map + Filtered Archive)
            dashboard.PanelTrimFocus.Visibility = Visibility.Collapsed;
            dashboard.TabTestArena.IsChecked = true;
            dashboard.TestArenaControl.SetSchedulerVisible(false);
            dashboard.TestArenaView.ScrollToTop();
            dashboard.UpdateLayout();
            string dashCards = Path.Combine(targetDir, "dashboard_test_arena_cards.png");
            RenderWindowToPng(dashboard, dashWidth, dashHeight, dashCards);
            results.Add(dashCards);
            Console.WriteLine($"  [7/9] Test Arena Battle Cards  -> {dashCards}");

            // 2d. Dashboard Test Arena Expanded Scheduler Form
            dashboard.TestArenaControl.SetSchedulerVisible(true);
            dashboard.TestArenaView.ScrollToVerticalOffset(300);
            dashboard.UpdateLayout();
            string dashForm = Path.Combine(targetDir, "dashboard_test_arena_form.png");
            RenderWindowToPng(dashboard, dashWidth, dashHeight, dashForm);
            results.Add(dashForm);
            Console.WriteLine($"  [8/9] Test Arena Form          -> {dashForm}");

            // 2d-2. Test Arena Archive & Calendar Overview
            dashboard.TestArenaControl.SetSchedulerVisible(false);
            dashboard.TestArenaView.ScrollToVerticalOffset(420);
            dashboard.UpdateLayout();
            string dashHistory = Path.Combine(targetDir, "dashboard_test_arena_history.png");
            RenderWindowToPng(dashboard, dashWidth, dashHeight, dashHistory);
            results.Add(dashHistory);
            Console.WriteLine($"  [*]   Test Arena History       -> {dashHistory}");

            // 2e. Dashboard Settings
            dashboard.TabSettings.IsChecked = true;
            dashboard.UpdateLayout();
            string dashSettings = Path.Combine(targetDir, "dashboard_settings.png");
            RenderWindowToPng(dashboard, dashWidth, dashHeight, dashSettings);
            results.Add(dashSettings);
            Console.WriteLine($"  [9/9] Dashboard Settings       -> {dashSettings}");

            // Capture the dedicated HUD drawers after the dashboard fixtures.
            engine.Reset();
            hud.ApplyStartupMomentum();
            hud.ExamDrawers.ExamPromptDrawer.Visibility = Visibility.Collapsed;
            hud.TaskDrawer.SetOpen(true, animate: false);
            hud.UpdateLayout();
            string hudTasks = Path.Combine(targetDir, "hud_task_drawer.png");
            RenderWindowToPng(hud, hudWidth, (int)Math.Ceiling(hud.ActualHeight), hudTasks);
            results.Add(hudTasks);
            Console.WriteLine($"  [*]   HUD Task Drawer          -> {hudTasks}");

            hud.PromptDebriefForTest(storage.GetScheduledTests().First(test => test.State == TestState.Completed));
            hud.TaskDrawer.SetOpen(false, animate: false);
            hud.UpdateLayout();
            string hudDebrief = Path.Combine(targetDir, "hud_exam_debrief.png");
            RenderWindowToPng(hud, hudWidth, (int)Math.Ceiling(hud.ActualHeight), hudDebrief);
            results.Add(hudDebrief);
            Console.WriteLine($"  [*]   HUD Exam Debrief         -> {hudDebrief}");

            // Compact Ghost Pill snapshot (isolated instance so expanded HUD animations are never affected)
            engine.Reset();
            storage.Settings.GhostModeEnabled = true;
            storage.Settings.IdleOpacity = 1.0;
            storage.Settings.MicroCommitmentBarEnabled = true;
            engine.StartFocus();
            engine.SimulateFocusForTesting(3 * 60 * 1000 + 5 * 1000);
            var ghostHud = new HudWindow(engine, storage, notifications, () => { });
            ghostHud.WindowStartupLocation = WindowStartupLocation.Manual;
            ghostHud.Left = -32000;
            ghostHud.Top = -32000;
            ghostHud.Show();
            ghostHud.ExamDrawers.ExamPromptDrawer.Visibility = Visibility.Collapsed;
            ghostHud.RefreshSettings();
            ghostHud.UpdateLayout();
            string hudGhostPill = Path.Combine(targetDir, "hud_ghost_pill.png");
            RenderWindowToPng(ghostHud, hudWidth, (int)Math.Max(110, Math.Ceiling(ghostHud.ActualHeight)), hudGhostPill);
            results.Add(hudGhostPill);
            Console.WriteLine($"  [*]   HUD Compact Ghost Pill   -> {hudGhostPill}");
            ghostHud.Cleanup();
            ghostHud.Close();

            dashboard.ForceClose();

            hud.Cleanup();
            hud.Close();
        }
        finally
        {
            if (Directory.Exists(tempStorageDir))
            {
                try { Directory.Delete(tempStorageDir, true); } catch { }
            }
        }

        return results;
    }

    private static void RenderWindowToPng(Window window, int width, int height, string filePath)
    {
        window.UpdateLayout();

        // 2x Retina resolution (192 DPI)
        int scale = 2;
        int renderWidth = width * scale;
        int renderHeight = height * scale;

        var rtb = new RenderTargetBitmap(renderWidth, renderHeight, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        rtb.Render(window);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        using var stream = File.Create(filePath);
        encoder.Save(stream);
    }

    private static void SeedShowcaseData(StorageService storage)
    {
        // 1. Today's focus session (enable full modules for visual showcase suite)
        DateTime today = DateTime.Today;
        storage.Settings.GhostModeEnabled = false;
        storage.Settings.PlaySound = false;
        storage.Settings.ShowToast = false;
        storage.Settings.VaultEnabled = true;
        storage.Settings.DriftTrackingEnabled = true;
        storage.Settings.AggressiveDriftAlertEnabled = true;
        storage.Settings.TestArenaEnabled = true;
        storage.RecordSession(4 * 3600 * 1000 + 15 * 60 * 1000, 45 * 60 * 1000, 0, 5.0);
        storage.Data.VaultBalanceMs = 3_600_000;

        // 2. Historical sessions for heatmap richness
        for (int i = 1; i <= 21; i++)
        {
            DateTime pastDate = today.AddDays(-i);
            if (pastDate.DayOfWeek != DayOfWeek.Sunday)
            {
                long pastFocus = (2 + (i % 5)) * 3600 * 1000 + 20 * 60 * 1000;
                string dateKey = pastDate.ToString("yyyy-MM-dd");
                storage.Data.DailyStats[dateKey] = new DailyStats
                {
                    Date = dateKey,
                    FocusMs = pastFocus,
                    BreakMs = pastFocus / 5,
                    DriftMs = (i % 3 == 0) ? 10 * 60 * 1000 : 0
                };
            }
        }

        // 3. Planned Tasks
        storage.AddTodo("Revise Computer Networks");
        storage.AddTodo("50 Practice MCQs · GateOverflow");
        string tomorrowKey = StorageService.GetTomorrowStudyDateKey();
        storage.AddTodo("Algorithms: Minimum Spanning Trees & Prim's", overrideDateKey: tomorrowKey);
        storage.AddTodo("OS #2 Multi Level Paging GateOverflow", overrideDateKey: tomorrowKey);

        // 4. Recurring Habit
        storage.Data.RecurringTodos.Add(new RecurringTodoTemplate
        {
            Text = "Morning Deep Work Ritual · Keep the Ink Wet",
            IsActive = true,
            Order = 0
        });

        // 5. Scheduled Tests
        storage.Data.ScheduledTests.Add(new ScheduledTestItem
        {
            Title = "OS #1 Process Synchronization",
            ScheduledTime = DateTime.Today.AddHours(10),
            TestUrl = "https://gateoverflow.in/quiz/?exam_id=992",
            PortalUrl = "https://gateoverflow.in",
            State = TestState.PreFlight
        });
        storage.Data.ScheduledTests.Add(new ScheduledTestItem
        {
            Title = "CN #4 Network Layer",
            ScheduledTime = DateTime.Today.AddHours(19),
            TestUrl = "https://gateoverflow.in/quiz/?exam_id=1964",
            PortalUrl = "https://gateoverflow.in",
            State = TestState.Scheduled,
            ResultPdfPath = @"C:\Scorecards\CN4_Analysis.pdf"
        });
        storage.Data.ScheduledTests.Add(new ScheduledTestItem
        {
            Title = "CN #6 Routing Algorithms & Transport",
            ScheduledTime = DateTime.Today.AddHours(21),
            TestUrl = "https://gateoverflow.in/quiz/?exam_id=1377",
            PortalUrl = "https://gateoverflow.in",
            State = TestState.Scheduled,
            IsLockedIn = true
        });
        storage.Data.ScheduledTests.Add(new ScheduledTestItem
        {
            Title = "OS #2 Concurrency & Semaphores",
            ScheduledTime = DateTime.Today.AddDays(-1).AddHours(14),
            CompletedAt = DateTime.Today.AddDays(-1).AddHours(15),
            TestUrl = "https://gateoverflow.in/quiz/?exam_id=1020",
            PortalUrl = "https://gateoverflow.in",
            State = TestState.Shelved
        });
        storage.Data.ScheduledTests.Add(new ScheduledTestItem
        {
            Title = "CN #3 Hamming Codes and CRC",
            ScheduledTime = DateTime.Today.AddDays(-3).AddHours(10),
            CompletedAt = DateTime.Today.AddDays(-3).AddHours(11),
            TestUrl = "https://gateoverflow.in/quiz/?exam_id=1062",
            PortalUrl = "https://gateoverflow.in",
            State = TestState.Completed,
            Score = "23/25",
            ActualFocusDurationMs = 48 * 60 * 1000,
            Notes = "Revise CRC polynomials",
            ResultPdfPath = @"C:\Scorecards\CN3_Analysis.pdf"
        });
        storage.Data.ScheduledTests.Add(new ScheduledTestItem
        {
            Title = "DBMS #2 Transactions & Concurrency",
            ScheduledTime = DateTime.Today.AddDays(-2).AddHours(20),
            CompletedAt = DateTime.Today.AddDays(-2).AddHours(20).AddMinutes(5),
            TestUrl = "https://gateoverflow.in/quiz/?exam_id=1080",
            PortalUrl = "https://gateoverflow.in",
            State = TestState.Forfeited,
            Score = "What a Pixie",
            IsLockedIn = true
        });

        storage.SaveData();
    }
}
