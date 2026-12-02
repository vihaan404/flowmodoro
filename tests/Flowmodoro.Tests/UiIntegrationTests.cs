using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Flowmodoro.Models;
using Flowmodoro.Services;
using Flowmodoro.Views;
using Xunit;

namespace Flowmodoro.Tests;

[Collection("WpfUi")]
public class UiIntegrationTests
{
    private static void RunOnStaThread(Action action)
    {
        Exception? captured = null;
        var thread = new Thread(() =>
        {
            try
            {
                if (System.Windows.Application.Current == null)
                {
                    var app = new Flowmodoro.App();
                    app.InitializeComponent();
                }
                action();
            }
            catch (Exception ex)
            {
                captured = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (captured != null)
        {
            throw new InvalidOperationException($"STA UI test failed: {captured.Message}", captured);
        }
    }

    private static void DrainDispatcher(Dispatcher dispatcher) =>
        dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);

    [Fact]
    public void HudWindow_And_DashboardWindow_InitializeAndRenderAllStatesCleanly()
    {
        string testDir = Path.Combine(Path.GetTempPath(), "FlowmodoroUiTests_" + Guid.NewGuid().ToString("N"));
        try
        {
            RunOnStaThread(() =>
            {
                var storage = new StorageService(testDir);
                storage.Settings.PlaySound = false;
                storage.Settings.VaultEnabled = true;
                storage.Settings.DriftTrackingEnabled = true;
                storage.Settings.AggressiveDriftAlertEnabled = true;
                storage.Settings.TestArenaEnabled = true;
                storage.SaveSettings();
                storage.AddTodo("Complete Electromagnetic Theory PYQs");
                storage.AddRecurringTemplate("Daily 30m Calculus Revision");
                storage.RecordSession(1_800_000, 300_000, 120_000, 5.0);

                var engine = new TimerEngine(storage);
                var notifications = new NotificationService(storage.Settings);

                // 1. Verify HudWindow XAML initialization and state transitions (Idle -> Warmup -> Focus -> Break -> Drift -> Idle)
                var hud = new HudWindow(engine, storage, notifications, () => { });

                // 2. Verify DashboardWindow XAML initialization, Ledger, Heatmap, Trend Chart, Tasks, Habits, and Settings
                var dashboard = new DashboardWindow(storage, engine, hud);
                dashboard.RefreshData();

                var arena = dashboard.TestArenaControl;
                var exam = new ScheduledTestItem { Title = "Refresh regression", ScheduledTime = DateTime.Today.AddDays(1).AddHours(10) };
                storage.AddScheduledTest(exam);
                DrainDispatcher(dashboard.Dispatcher);
                Assert.Empty(arena.ScheduledTestsPanel.Children);

                dashboard.ShowActivated = false;
                dashboard.WindowStartupLocation = WindowStartupLocation.Manual;
                dashboard.Left = -32000;
                dashboard.Top = -32000;
                dashboard.Show();
                dashboard.TabTestArena.IsChecked = true;
                Assert.Equal("1 scheduled", arena.TxtUpcomingCount.Text);
                var previousHeader = arena.ScheduledTestsPanel.Children[0];

                var exam2 = new ScheduledTestItem { Title = "Second edit", ScheduledTime = exam.ScheduledTime.AddHours(1) };
                storage.AddScheduledTest(exam2);
                storage.SetMeltdownState(true, null);
                Assert.Equal("1 scheduled", arena.TxtUpcomingCount.Text);
                Assert.Same(previousHeader, arena.ScheduledTestsPanel.Children[0]);
                DrainDispatcher(dashboard.Dispatcher);
                Assert.Equal("2 scheduled", arena.TxtUpcomingCount.Text);
                Assert.NotSame(previousHeader, arena.ScheduledTestsPanel.Children[0]);
                Assert.Equal(Visibility.Visible, arena.MeltdownHazardBanner.Visibility);
                dashboard.Hide();
                storage.DeleteScheduledTest(exam2.Id);
                storage.SetMeltdownState(false, null);
                DrainDispatcher(dashboard.Dispatcher);
                Assert.Equal("2 scheduled", arena.TxtUpcomingCount.Text);
                dashboard.Show();
                Assert.Equal("1 scheduled", arena.TxtUpcomingCount.Text);

                dashboard.TabHistory.IsChecked = true;
                var tasks = dashboard.HistoryViewControl.TaskEditor;
                Assert.Equal("2", tasks.RunTodoTotal.Text);
                Assert.True(HabitsTodosCoordinator.AddTask(storage, engine, "  Shared   task  ", startFocus: false));
                var added = storage.GetTodayTodos().Find(task => task.Text == "Shared task")!;
                Assert.NotNull(added);
                HabitsTodosCoordinator.MoveTask(storage, added.Id, -2);
                HabitsTodosCoordinator.ToggleTodo(storage, added.Id);
                DrainDispatcher(dashboard.Dispatcher);

                Assert.Equal(added.Id, storage.GetTodayTodos()[0].Id);
                Assert.Equal("3", tasks.RunTodoTotal.Text);
                Assert.Equal("1", tasks.RunTodoDone.Text);
                Assert.Equal("1/3", hud.TxtTodoBtnCount.Text);

                Assert.True(HabitsTodosCoordinator.AddTask(storage, engine, "Tomorrow only", startFocus: true, tomorrow: true));
                Assert.Equal(TimerState.Idle, engine.CurrentState);
                tasks.SelectTomorrowTodos();
                Assert.Equal("1 queued", tasks.RunTodoDone.Text + tasks.RunTodoTotal.Text);
                Assert.Equal("1/3", hud.TxtTodoBtnCount.Text);
                dashboard.Hide();

                Assert.True(HabitsTodosCoordinator.AddTask(storage, engine, "Start on this task", startFocus: true));
                Assert.Equal("Start on this task", storage.GetTodayTodos()[0].Text);
                Assert.Equal(TimerState.Focus, engine.CurrentState);
                Assert.False(engine.IsHostageModeActive);

                engine.SimulateFocusForTesting(600_000);

                // Verify 5.1 Pause & Resume preserves accrued focus time
                engine.PauseFocus();
                Assert.Equal(TimerState.Paused, engine.CurrentState);
                Assert.True(engine.GetCurrentFocusMs() >= 600_000);

                engine.ResumeFocus();
                Assert.Equal(TimerState.Focus, engine.CurrentState);
                Assert.True(engine.GetCurrentFocusMs() >= 600_000);

                engine.PauseFocus();
                Assert.Equal(TimerState.Paused, engine.CurrentState);

                // Taking break directly from Paused state works seamlessly
                engine.TakeBreak();
                Assert.Equal(TimerState.Break, engine.CurrentState);

                // Verify Center-Screen Hostage Mode and progressive scale escalation during Drift
                engine.SimulateDriftForTesting(60_000); // 1m drift -> 1.0x
                Assert.Equal(TimerState.Drift, engine.CurrentState);
                Assert.True(engine.IsHostageModeActive);
                Assert.Equal(1.0, engine.GetHostageScaleMultiplier());

                engine.SimulateDriftForTesting(180_000); // 3m total drift -> 1.15x
                Assert.Equal(1.15, engine.GetHostageScaleMultiplier());

                engine.SimulateDriftForTesting(360_000); // 6m total drift -> 1.30x
                Assert.Equal(1.30, engine.GetHostageScaleMultiplier());

                // Resetting returns to Idle, releases Hostage Mode, and resets scale to 1.0x
                engine.Reset();
                Assert.Equal(TimerState.Idle, engine.CurrentState);
                Assert.False(engine.IsHostageModeActive);
                Assert.Equal(1.0, engine.GetHostageScaleMultiplier());

                DrainDispatcher(hud.Dispatcher);
                hud.BtnToggleTodos.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                Assert.Equal(Visibility.Visible, hud.TaskDrawer.Visibility);
                Assert.Same(hud.FindResource("HiddenScrollBarStyle"), hud.TaskDrawer.TodoScrollViewer.Style);
                Assert.Equal("Start on this task", hud.TaskDrawer.TopTaskTitle);

                exam.TestLaunched = true;
                storage.UpdateScheduledTest(exam);
                Assert.Equal(Visibility.Visible, hud.ExamDrawers.ExamPromptDrawer.Visibility);
                Assert.Equal(Visibility.Collapsed, hud.TaskDrawer.Visibility);
                hud.ExamDrawers.BtnHudAttemptExam.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                Assert.Equal(TimerState.Focus, engine.CurrentState);
                Assert.Equal(Visibility.Collapsed, hud.ExamDrawers.ExamPromptDrawer.Visibility);
                engine.FinishExamAttempt(exam.Id);
                Assert.True(hud.ExamDrawers.HasPendingDebrief);
                Assert.Equal(exam.Title, hud.ExamDrawers.TxtDebriefTestTitle.Text);
                Assert.Equal(Visibility.Visible, hud.ExamDrawers.ScorecardDebriefDrawer.Visibility);

                hud.ExamDrawers.TxtDebriefScore.Text = "22/25";
                hud.ExamDrawers.BtnSaveDebrief.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                Assert.False(hud.ExamDrawers.HasPendingDebrief);
                Assert.Equal("22/25", storage.GetScheduledTests().Single(item => item.Id == exam.Id).Score);

                // 3. Verify ResetToTopCenter preserves horizontal center + top anchor in settings
                hud.ResetToTopCenter();
                Assert.NotNull(storage.Settings.WindowCenterX);
                Assert.Equal(30.0, storage.Settings.WindowTop);
                Assert.Equal("Center", storage.Settings.WindowHorizontalAnchor);
                Assert.Equal("Top", storage.Settings.WindowVerticalAnchor);
                Assert.Equal(50.0, storage.Settings.WindowAnchorY);
                Assert.Equal(new System.Windows.Point(0.5, 0.0), hud.HudCardHost.RenderTransformOrigin);

                // 4. Verify restoring a bottom-right docked HUD configures Right/Bottom folding anchor
                var work = SystemParameters.WorkArea;
                storage.Settings.WindowLeft = work.Right - 460.0 + 28.0 - 14.0;
                storage.Settings.WindowTop = work.Bottom - 232.0 + 32.0 - 14.0;
                storage.Settings.WindowCenterX = storage.Settings.WindowLeft + 230.0;
                storage.Settings.WindowAnchorY = work.Bottom - 14.0;
                storage.Settings.WindowHorizontalAnchor = "Right";
                storage.Settings.WindowVerticalAnchor = "Bottom";
                storage.SaveSettings();

                var bottomRightHud = new HudWindow(engine, storage, notifications, () => { });
                Assert.NotNull(bottomRightHud.CurrentDockAnchor);
                Assert.Equal(HudHorizontalAnchor.Right, bottomRightHud.CurrentDockAnchor!.Value.Horizontal);
                Assert.Equal(HudVerticalAnchor.Bottom, bottomRightHud.CurrentDockAnchor!.Value.Vertical);
                Assert.Equal(System.Windows.HorizontalAlignment.Right, bottomRightHud.HudCardHost.HorizontalAlignment);
                Assert.Equal(new System.Windows.Point(1.0, 1.0), bottomRightHud.HudCardHost.RenderTransformOrigin);
                bottomRightHud.Cleanup();

                // 5. Verify compact Ghost Pill wraps progress ring around dot instead of showing horizontal bar
                Assert.Null(HudWindow.BuildGhostProgressGeometry(0.0));
                Assert.NotNull(HudWindow.BuildGhostProgressGeometry(0.35));
                Assert.NotNull(HudWindow.BuildGhostProgressGeometry(0.75));
                Assert.NotNull(HudWindow.BuildGhostProgressGeometry(1.0));

                storage.Settings.GhostModeEnabled = true;
                storage.Settings.MicroCommitmentBarEnabled = true;
                engine.StartFocus();
                engine.SimulateFocusForTesting(180_000); // 3m out of 5m micro-commitment (60%)
                hud.RefreshSettings();
                Assert.Equal(Visibility.Visible, hud.GhostDotContainer.Visibility);
                Assert.Equal(Visibility.Collapsed, hud.MicroCommitmentTrack.Visibility);
                Assert.Equal(Visibility.Visible, hud.GhostProgressTrack.Visibility);
                Assert.Equal(Visibility.Visible, hud.GhostProgressArc.Visibility);
                Assert.NotNull(hud.GhostProgressArc.Data);
                engine.Reset();
            });
        }
        finally
        {
            if (Directory.Exists(testDir))
            {
                try { Directory.Delete(testDir, true); } catch { }
            }
        }
    }

    [Fact]
    public void Phase5_GateCountdown_TargetPin_HabitRollover_And_FirstFocusStart_WorkCorrectly()
    {
        // 5.0 Dynamic GATE CSE Countdown (117 days left on 2026-10-12 -> 2027-02-06)
        var oct12Noon = new DateTime(2026, 10, 12, 12, 0, 0);
        var oct13LateNightBefore4Am = new DateTime(2026, 10, 13, 2, 30, 0); // Still 2026-10-12 study day
        var oct13MorningAfter4Am = new DateTime(2026, 10, 13, 8, 0, 0);    // Rolled over to 2026-10-13 study day

        Assert.Equal("117 days till gate", AppSettings.FormatMotivationalText("{gate_days} days till gate", oct12Noon));
        Assert.Equal("117 days till gate", AppSettings.FormatMotivationalText("118 days till gate", oct12Noon));
        Assert.Equal("117 days till gate", AppSettings.FormatMotivationalText("118 days till gate", oct13LateNightBefore4Am));
        Assert.Equal("116 days till gate", AppSettings.FormatMotivationalText("118 days till gate", oct13MorningAfter4Am));
        Assert.Equal("116 days till gate", AppSettings.FormatMotivationalText("{days_to:2027-02-06} days till gate", oct13MorningAfter4Am));

        string testDir = Path.Combine(Path.GetTempPath(), "FlowmodoroPhase5Tests_" + Guid.NewGuid().ToString("N"));
        try
        {
            var storage = new StorageService(testDir);

            // 5.2 Target-Pin moves selected task to #1 uncompleted position
            var t1 = storage.AddTodo("Task 1", overrideDateKey: "2026-10-12");
            var t2 = storage.AddTodo("Task 2", overrideDateKey: "2026-10-12");
            var t3 = storage.AddTodo("Task 3", overrideDateKey: "2026-10-12");

            storage.PinTodoToTop(t3.Id, "2026-10-12");
            var ordered = storage.GetTodayTodos("2026-10-12");
            Assert.Equal(t3.Id, ordered[0].Id);
            Assert.Equal(t1.Id, ordered[1].Id);
            Assert.Equal(t2.Id, ordered[2].Id);

            // 5.2 Recurring habit rollover collision fix: one-off task with same text does not block recurring habit
            string day1 = "2026-10-11";
            string day2 = "2026-10-12";
            var storageRollover = new StorageService(Path.Combine(testDir, "rollover"));
            storageRollover.Data.LastTodoRolloverDate = day1;
            var oneOffSameName = storageRollover.AddTodo("Revise TOC", overrideDateKey: day1);
            var habit = storageRollover.AddRecurringTemplate("Revise TOC");

            storageRollover.CheckAndPerformTodoRollover(day2);
            var day2Todos = storageRollover.GetTodayTodos(day2);
            // Under Zero-Rollover Protocol, prior day's one-off tasks do not roll over:
            Assert.DoesNotContain(day2Todos, t => t.Id == oneOffSameName.Id);
            Assert.Contains(day2Todos, t => t.RecurringTemplateId == habit.Id);

            // 5.3 FirstFocusStartLocal tracking
            storage.RecordFocusStart(new DateTime(2026, 10, 12, 9, 15, 0));
            storage.RecordFocusStart(new DateTime(2026, 10, 12, 14, 30, 0)); // Subsequent session should not overwrite first start
            Assert.Equal("09:15", storage.Data.DailyStats["2026-10-12"].FirstFocusStartLocal);

            // Verify Enso + Hanko Seal logo rendering and .ico generation
            Assert.NotNull(IconHelper.GetAppIcon());
            Assert.NotNull(IconHelper.GetWindowIconSource());
            string icoPath = Path.Combine(testDir, "app.ico");
            IconHelper.WriteMultiResIcoFile(icoPath);
            Assert.True(new FileInfo(icoPath).Length > 1000);
        }
        finally
        {
            if (Directory.Exists(testDir))
            {
                try { Directory.Delete(testDir, true); } catch { }
            }
        }
    }

    [Fact]
    public void MinimalMode_UiElements_HideOptionalModulesAndShowAltXHint()
    {
        string testDir = Path.Combine(Path.GetTempPath(), "FlowmodoroMinimalUiTests_" + Guid.NewGuid().ToString("N"));
        try
        {
            RunOnStaThread(() =>
            {
                var storage = new StorageService(testDir);
                storage.Settings.PlaySound = false;

                var engine = new TimerEngine(storage);
                var notifications = new NotificationService(storage.Settings);
                var hud = new HudWindow(engine, storage, notifications, () => { });
                var dashboard = new DashboardWindow(storage, engine, hud);
                dashboard.RefreshData();

                // Optional modules hidden by default on fresh install; Alt+X cue hidden until button hover
                Assert.Equal(Visibility.Collapsed, dashboard.TabTestArena.Visibility);
                Assert.Equal(Visibility.Collapsed, hud.VaultBadge.Visibility);
                Assert.Equal(Visibility.Collapsed, hud.DriftBadge.Visibility);
                Assert.Equal(Visibility.Collapsed, hud.BtnAmbientSound.Visibility);
                Assert.Equal(0.0, hud.BtnMainHotkeyHint.Opacity);
                Assert.Contains("Alt+X", hud.BtnMain.ToolTip?.ToString() ?? string.Empty);

                // Toggling modules on immediately updates Dashboard & HUD
                storage.Settings.TestArenaEnabled = true;
                storage.Settings.VaultEnabled = true;
                storage.Settings.AmbientSoundEnabled = true;
                dashboard.SyncModuleVisibility();
                hud.RefreshSettings();

                Assert.Equal(Visibility.Visible, dashboard.TabTestArena.Visibility);
                Assert.Equal(Visibility.Visible, hud.VaultBadge.Visibility);
                Assert.Equal(Visibility.Visible, hud.BtnAmbientSound.Visibility);

                dashboard.Close();
                hud.Close();
            });
        }
        finally
        {
            if (Directory.Exists(testDir))
            {
                try { Directory.Delete(testDir, true); } catch { }
            }
        }
    }
}
