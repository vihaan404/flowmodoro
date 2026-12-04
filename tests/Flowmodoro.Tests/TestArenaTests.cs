using System;
using System.IO;
using System.Linq;
using Flowmodoro.Models;
using Flowmodoro.Services;
using Flowmodoro.Views;
using Xunit;

namespace Flowmodoro.Tests;

public class TestArenaTests : IDisposable
{
    private readonly string _testDir;
    private readonly StorageService _storage;
    private readonly TimerEngine _engine;

    public TestArenaTests()
    {
        _testDir = Path.Combine(Path.GetTempPath(), "Flowmodoro_TestArena_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_testDir);
        _storage = new StorageService(_testDir);
        _storage.Settings.TestArenaEnabled = true;
        _engine = new TimerEngine(_storage);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_testDir))
            {
                Directory.Delete(_testDir, true);
            }
        }
        catch { }
    }

    [Fact]
    public void TestArena_AddAndRetrieveScheduledTests_MaintainsChronologicalOrder()
    {
        var testLater = new ScheduledTestItem
        {
            Title = "Full Mock Test 2",
            TestUrl = "https://example.com/test2",
            ScheduledTime = DateTime.Today.AddDays(2).AddHours(14)
        };

        var testSooner = new ScheduledTestItem
        {
            Title = "Algorithms Quiz 1",
            TestUrl = "https://example.com/quiz1",
            PortalUrl = "https://gateoverflow.in",
            ScheduledTime = DateTime.Today.AddHours(18)
        };

        _storage.AddScheduledTest(testLater);
        _storage.AddScheduledTest(testSooner);

        var list = _storage.GetScheduledTests();
        Assert.Equal(2, list.Count);
        Assert.Equal("Algorithms Quiz 1", list[0].Title);
        Assert.Equal("Full Mock Test 2", list[1].Title);
        Assert.Equal("https://gateoverflow.in", list[0].PortalUrl);
    }

    [Fact]
    public void TestArena_UpdateAndDeleteScheduledTest_PersistsProperly()
    {
        var test = new ScheduledTestItem
        {
            Title = "TOC Sectional 1",
            TestUrl = "https://example.com/toc1",
            ScheduledTime = DateTime.Today.AddHours(20)
        };

        _storage.AddScheduledTest(test);

        // Update
        test.Title = "TOC Sectional 1 - Revised";
        test.PortalUrl = "https://gateoverflow.in";
        _storage.UpdateScheduledTest(test);

        var retrieved = _storage.GetScheduledTests().First(t => t.Id == test.Id);
        Assert.Equal("TOC Sectional 1 - Revised", retrieved.Title);
        Assert.Equal("https://gateoverflow.in", retrieved.PortalUrl);

        // Delete
        bool deleted = _storage.DeleteScheduledTest(test.Id);
        Assert.True(deleted);
        Assert.Empty(_storage.GetScheduledTests());
    }

    [Fact]
    public void TestArena_ZeroRollover_StrictlyPrunesUnfinishedPriorTasks()
    {
        string yesterday = "2026-10-23";
        string today = "2026-10-24";

        var oldUnfinished = _storage.AddTodo("Do math problems", null, yesterday);
        var oldCompleted = _storage.AddTodo("Read syllabus", null, yesterday);
        _storage.ToggleTodo(oldCompleted.Id);
        _storage.Data.LastTodoRolloverDate = yesterday;
        _storage.SaveData();

        // Perform rollover check for today
        _storage.CheckAndPerformTodoRollover(today);

        var todayTasks = _storage.GetTodayTodos(today);

        // Under Zero-Rollover Protocol, neither finished nor unfinished prior tasks migrate to today:
        Assert.DoesNotContain(todayTasks, t => t.Id == oldUnfinished.Id);
        Assert.DoesNotContain(todayTasks, t => t.Id == oldCompleted.Id);
        Assert.Empty(todayTasks);
    }

    [Fact]
    public void TestArena_CompleteTestDebrief_RecordsScoreAndClearsActiveTest()
    {
        var test = new ScheduledTestItem
        {
            Title = "GateOverflow Weekly Quiz 3",
            TestUrl = "https://gateoverflow.in/quiz/3",
            ScheduledTime = DateTime.Today.AddHours(11),
            State = TestState.Active
        };
        _storage.AddScheduledTest(test);
        _storage.Data.ActiveScheduledTestId = test.Id;
        _storage.SetMeltdownState(active: false, graceExpiry: DateTime.UtcNow.AddMinutes(5));

        // Submit debrief
        _engine.CompleteTestDebrief(test.Id, "29 / 33", "Silly mistake on heap question, speed was good");

        var updated = _storage.GetScheduledTests().First(t => t.Id == test.Id);
        Assert.Equal(TestState.Completed, updated.State);
        Assert.Equal("29 / 33", updated.Score);
        Assert.Equal("Silly mistake on heap question, speed was good", updated.Notes);
        Assert.NotNull(updated.CompletedAt);

        // Active test and meltdown cleared
        Assert.Null(_storage.Data.ActiveScheduledTestId);
        Assert.False(_storage.Data.IsReactorMeltdownActive);
        Assert.Null(_storage.Data.MeltdownGraceExpiryUtc);
    }

    [Fact]
    public void TestArena_ReigniteActiveTest_ClearsMeltdownAndStartsFocus()
    {
        var test = new ScheduledTestItem
        {
            Title = "Compilers Quiz 1",
            TestUrl = "https://example.com/compilers",
            ScheduledTime = DateTime.Today.AddHours(12),
            State = TestState.Breached
        };
        _storage.AddScheduledTest(test);
        _storage.Data.ActiveScheduledTestId = test.Id;
        _storage.SetMeltdownState(active: true, graceExpiry: null);

        // User clicks Re-ignite Test
        _engine.ReigniteActiveTest();

        Assert.False(_storage.Data.IsReactorMeltdownActive);
        Assert.Null(_storage.Data.MeltdownGraceExpiryUtc);
        Assert.Equal(TimerState.Focus, _engine.CurrentState);

        var updated = _storage.GetScheduledTests().First(t => t.Id == test.Id);
        Assert.Equal(TestState.Active, updated.State);
    }

    [Fact]
    public void TestArena_DebriefWithPdfAttachment_SavesPdfPath()
    {
        var test = new ScheduledTestItem
        {
            Title = "Algorithms Sectional",
            TestUrl = "https://example.com/algo",
            ScheduledTime = DateTime.Today.AddHours(14),
            State = TestState.Active
        };
        _storage.AddScheduledTest(test);
        _storage.Data.ActiveScheduledTestId = test.Id;

        string dummyPdf = Path.Combine(_testDir, "quiz_score.pdf");
        File.WriteAllText(dummyPdf, "%PDF-1.4 dummy content");

        _engine.CompleteTestDebrief(test.Id, "24 / 25", "High accuracy", dummyPdf);

        var updated = _storage.GetScheduledTests().First(t => t.Id == test.Id);
        Assert.Equal(TestState.Completed, updated.State);
        Assert.Equal("24 / 25", updated.Score);
        Assert.NotNull(updated.ResultPdfPath);
        Assert.True(File.Exists(updated.ResultPdfPath));
        Assert.Contains("quiz_score.pdf", updated.ResultPdfPath);
    }

    [Fact]
    public void TestArena_ScheduleAcrossMultipleMonths_SortedProperly()
    {
        var testNov = new ScheduledTestItem
        {
            Title = "November Weekly Quiz",
            TestUrl = "https://example.com/nov",
            ScheduledTime = new DateTime(2026, 11, 15, 10, 0, 0)
        };
        var testDec = new ScheduledTestItem
        {
            Title = "December Full Mock",
            TestUrl = "https://example.com/dec",
            ScheduledTime = new DateTime(2026, 12, 6, 14, 0, 0)
        };
        var testOct = new ScheduledTestItem
        {
            Title = "October Sectional",
            TestUrl = "https://example.com/oct",
            ScheduledTime = new DateTime(2026, 10, 31, 18, 0, 0)
        };

        _storage.AddScheduledTest(testDec);
        _storage.AddScheduledTest(testOct);
        _storage.AddScheduledTest(testNov);

        var list = _storage.GetScheduledTests();
        Assert.Equal(3, list.Count);
        Assert.Equal("October Sectional", list[0].Title);
        Assert.Equal("November Weekly Quiz", list[1].Title);
        Assert.Equal("December Full Mock", list[2].Title);
    }

    [Fact]
    public void TestArena_SnoozeActiveTest_ReschedulesBy5Minutes()
    {
        var test = new ScheduledTestItem
        {
            Title = "OS Quiz 1",
            TestUrl = "https://example.com/os",
            ScheduledTime = DateTime.Now,
            State = TestState.Breached
        };
        _storage.AddScheduledTest(test);
        _storage.Data.ActiveScheduledTestId = test.Id;
        _storage.SetMeltdownState(active: true, graceExpiry: null);

        _engine.SnoozeActiveTest(5);

        var updated = _storage.GetScheduledTests().First(t => t.Id == test.Id);
        Assert.Equal(TestState.Scheduled, updated.State);
        Assert.False(updated.PreFlightLaunched);
        Assert.False(updated.TestLaunched);
        Assert.True(updated.ScheduledTime >= DateTime.Now.AddMinutes(4));
        Assert.False(_storage.Data.IsReactorMeltdownActive);
        Assert.Null(_storage.Data.ActiveScheduledTestId);
    }

    [Fact]
    public void TestArena_ClearMeltdownManual_StabilizesReactor()
    {
        var test = new ScheduledTestItem
        {
            Title = "DBMS Quiz 1",
            TestUrl = "https://example.com/dbms",
            ScheduledTime = DateTime.Now,
            State = TestState.Breached
        };
        _storage.AddScheduledTest(test);
        _storage.Data.ActiveScheduledTestId = test.Id;
        _storage.SetMeltdownState(active: true, graceExpiry: null);

        _engine.ClearMeltdownManual();

        Assert.False(_storage.Data.IsReactorMeltdownActive);
        Assert.Null(_storage.Data.MeltdownGraceExpiryUtc);
        Assert.Null(_storage.Data.ActiveScheduledTestId);

        var updated = _storage.GetScheduledTests().First(t => t.Id == test.Id);
        Assert.Equal(TestState.Completed, updated.State);
    }

    [Fact]
    public void TestArena_StartExamAttempt_StartsFocusWithoutBreach()
    {
        var test = new ScheduledTestItem
        {
            Title = "CN #3 Flow Control",
            TestUrl = "https://gateoverflow.in/quiz/?exam_id=1060",
            ScheduledTime = DateTime.Now
        };
        _storage.AddScheduledTest(test);

        bool eventFired = false;
        _engine.ExamAttemptStarted += (t) => { eventFired = true; };

        _engine.StartExamAttempt(test.Id);

        Assert.True(eventFired);
        Assert.Equal(TimerState.Focus, _engine.CurrentState);
        Assert.Equal(test.Id, _storage.Data.ActiveScheduledTestId);
        Assert.False(_storage.Data.IsReactorMeltdownActive);
        Assert.Null(_storage.Data.MeltdownGraceExpiryUtc);

        var updated = _storage.GetScheduledTests().First(t => t.Id == test.Id);
        Assert.Equal(TestState.Active, updated.State);
    }

    [Fact]
    public void TestArena_SettleShortFocusDuringExam_DoesNotTriggerBreach()
    {
        var test = new ScheduledTestItem
        {
            Title = "CN #3 Flow Control",
            TestUrl = "https://gateoverflow.in/quiz/?exam_id=1060",
            ScheduledTime = DateTime.Now
        };
        _storage.AddScheduledTest(test);
        _engine.StartExamAttempt(test.Id);

        // Simulate focus running for only a few seconds and stopping
        _engine.Reset();

        // Must NOT trigger breach or meltdown!
        Assert.False(_storage.Data.IsReactorMeltdownActive);
        Assert.Null(_storage.Data.MeltdownGraceExpiryUtc);
        var updated = _storage.GetScheduledTests().First(t => t.Id == test.Id);
        Assert.NotEqual(TestState.Breached, updated.State);
    }

    [Fact]
    public void TestArena_FinishExamAttempt_FiresDebriefPrompt()
    {
        var test = new ScheduledTestItem
        {
            Title = "CN #3 Flow Control",
            TestUrl = "https://gateoverflow.in/quiz/?exam_id=1060",
            ScheduledTime = DateTime.Now
        };
        _storage.AddScheduledTest(test);
        _engine.StartExamAttempt(test.Id);

        bool debriefFired = false;
        long reportedDuration = -1;
        _engine.TestCompletedPromptRequested += (t, dur) =>
        {
            debriefFired = true;
            reportedDuration = dur;
        };

        _engine.FinishExamAttempt(test.Id);

        Assert.True(debriefFired);
        Assert.Equal(TimerState.Idle, _engine.CurrentState);
    }

    [Fact]
    public void TestArena_4AmRollover_MarksPriorUnattemptedTestsAsMissed()
    {
        string yesterdayKey = "2026-10-26";
        string todayKey = "2026-10-27";

        var oldTest = new ScheduledTestItem
        {
            Title = "CN #3 Flow Control",
            TestUrl = "https://gateoverflow.in/quiz/?exam_id=1060",
            ScheduledTime = new DateTime(2026, 10, 26, 14, 0, 0),
            State = TestState.Scheduled,
            TestLaunched = true
        };
        _storage.AddScheduledTest(oldTest);
        _storage.Data.LastTodoRolloverDate = yesterdayKey;
        _storage.SaveData();

        // 4:00 AM Rollover triggers for todayKey
        _storage.CheckAndPerformTodoRollover(todayKey);

        var updated = _storage.GetScheduledTests().First(t => t.Id == oldTest.Id);
        Assert.Equal(TestState.Missed, updated.State);
        Assert.Equal("Missed (Unattempted)", updated.Score);
        Assert.NotNull(updated.CompletedAt);

        // Crucial: Must NOT trigger reactor meltdown for tomorrow!
        Assert.False(_storage.Data.IsReactorMeltdownActive);
        Assert.Null(_storage.Data.MeltdownGraceExpiryUtc);
    }

    [Fact]
    public void TestArena_PushTestByOneHour_ResetsLaunchFlags()
    {
        var test = new ScheduledTestItem
        {
            Title = "Operating Systems Quiz 2",
            TestUrl = "https://gateoverflow.in/quiz/?exam_id=1070",
            ScheduledTime = DateTime.Today.AddHours(14),
            TestLaunched = true,
            PreFlightLaunched = true
        };
        _storage.AddScheduledTest(test);

        // User pushes test by 1 hour in Dashboard
        test.ScheduledTime = test.ScheduledTime.AddHours(1);
        test.TestLaunched = false;
        test.PreFlightLaunched = false;
        test.State = TestState.Scheduled;
        _storage.UpdateScheduledTest(test);

        var updated = _storage.GetScheduledTests().First(t => t.Id == test.Id);
        Assert.False(updated.TestLaunched);
        Assert.False(updated.PreFlightLaunched);
        Assert.Equal(TestState.Scheduled, updated.State);
        Assert.Equal(DateTime.Today.AddHours(15), updated.ScheduledTime);
    }

    [Fact]
    public void TestArena_FutureTestsAreNotMarkedMissedAtRollover()
    {
        string yesterdayKey = "2026-10-26";
        string todayKey = "2026-10-27";

        var todayTest = new ScheduledTestItem
        {
            Title = "Algorithms Quiz 4",
            TestUrl = "https://gateoverflow.in/quiz/?exam_id=1080",
            ScheduledTime = new DateTime(2026, 10, 27, 18, 0, 0),
            State = TestState.Scheduled
        };
        _storage.AddScheduledTest(todayTest);
        _storage.Data.LastTodoRolloverDate = yesterdayKey;
        _storage.SaveData();

        _storage.CheckAndPerformTodoRollover(todayKey);

        var updated = _storage.GetScheduledTests().First(t => t.Id == todayTest.Id);
        Assert.Equal(TestState.Scheduled, updated.State);
        Assert.Null(updated.Score);
    }

    [Fact]
    public void TestArena_RestoreCompletedTest_ReturnsToUpcomingAndClearsCompletion()
    {
        var test = new ScheduledTestItem
        {
            Title = "CN #4 Network Layer",
            TestUrl = "https://gateoverflow.in/quiz/?exam_id=1064",
            ScheduledTime = DateTime.Today.AddDays(1).AddHours(12),
            State = TestState.Completed,
            CompletedAt = DateTime.UtcNow,
            TestLaunched = true,
            Score = "Completed"
        };
        _storage.AddScheduledTest(test);

        // Simulate restore
        test.State = TestState.Scheduled;
        test.CompletedAt = null;
        test.Score = null;
        test.TestLaunched = false;
        test.PreFlightLaunched = false;
        if (test.ScheduledTime < DateTime.Now)
        {
            test.ScheduledTime = DateTime.Now.AddHours(1);
        }
        _storage.UpdateScheduledTest(test);

        var retrieved = _storage.GetScheduledTests().First(t => t.Id == test.Id);
        Assert.Equal(TestState.Scheduled, retrieved.State);
        Assert.Null(retrieved.CompletedAt);
        Assert.Null(retrieved.Score);
        Assert.False(retrieved.TestLaunched);
        Assert.Equal(DateTime.Today.AddDays(1).AddHours(12), retrieved.ScheduledTime);
    }

    [Fact]
    public void TestArena_ShelveTest_MovesToShelvedStateAndPreservesMetadata()
    {
        var test = new ScheduledTestItem
        {
            Title = "OS #2 Concurrency & Semaphores",
            TestUrl = "https://gateoverflow.in/quiz/?exam_id=1020",
            PortalUrl = "https://gateoverflow.in",
            ScheduledTime = DateTime.Today.AddHours(16),
            State = TestState.Scheduled
        };
        _storage.AddScheduledTest(test);

        // Shelve the test
        test.State = TestState.Shelved;
        test.CompletedAt = DateTime.UtcNow;
        test.TestLaunched = false;
        test.PreFlightLaunched = false;
        _storage.UpdateScheduledTest(test);

        var retrieved = _storage.GetScheduledTests().First(t => t.Id == test.Id);
        Assert.Equal(TestState.Shelved, retrieved.State);
        Assert.NotNull(retrieved.CompletedAt);
        Assert.Equal("OS #2 Concurrency & Semaphores", retrieved.Title);
        Assert.Equal("https://gateoverflow.in/quiz/?exam_id=1020", retrieved.TestUrl);
    }

    [Fact]
    public void TestArena_RescheduleShelvedToTomorrow_RestoresToScheduled()
    {
        var test = new ScheduledTestItem
        {
            Title = "TOC #1 Finite Automata",
            TestUrl = "https://gateoverflow.in/quiz/?exam_id=1030",
            ScheduledTime = DateTime.Today.AddHours(14),
            State = TestState.Shelved,
            CompletedAt = DateTime.UtcNow
        };
        _storage.AddScheduledTest(test);

        // Rebook to Tomorrow
        DateTime baseDate = DateTime.Today.AddDays(1);
        test.ScheduledTime = new DateTime(baseDate.Year, baseDate.Month, baseDate.Day, test.ScheduledTime.Hour, test.ScheduledTime.Minute, 0);
        test.State = TestState.Scheduled;
        test.Score = null;
        test.CompletedAt = null;
        test.TestLaunched = false;
        test.PreFlightLaunched = false;
        _storage.UpdateScheduledTest(test);

        var retrieved = _storage.GetScheduledTests().First(t => t.Id == test.Id);
        Assert.Equal(TestState.Scheduled, retrieved.State);
        Assert.Null(retrieved.CompletedAt);
        Assert.Null(retrieved.Score);
        Assert.Equal(DateTime.Today.AddDays(1).AddHours(14), retrieved.ScheduledTime);
    }

    [Fact]
    public void TestArena_ShelvedTest_DoesNotTriggerMeltdown()
    {
        var shelvedPast = new ScheduledTestItem
        {
            Title = "DBMS #3 Normalization",
            TestUrl = "https://gateoverflow.in/quiz/?exam_id=1040",
            ScheduledTime = DateTime.Today.AddDays(-2).AddHours(10),
            State = TestState.Shelved,
            CompletedAt = DateTime.Today.AddDays(-2).AddHours(11)
        };
        _storage.AddScheduledTest(shelvedPast);

        // Check if meltdown is active
        Assert.False(_storage.Data.IsReactorMeltdownActive);

        var retrieved = _storage.GetScheduledTests().First(t => t.Id == shelvedPast.Id);
        Assert.Equal(TestState.Shelved, retrieved.State);
    }

    [Fact]
    public void TestArena_GetScoutPortalUrl_ResolvesGateOverflowExamPage()
    {
        var testGate = new ScheduledTestItem
        {
            Title = "CN #4 Network Layer",
            TestUrl = "https://gateoverflow.in/quiz/?exam_id=1064",
            PortalUrl = "https://gateoverflow.in"
        };
        string scoutUrl = DashboardWindow.GetScoutPortalUrl(testGate);
        Assert.Equal("https://gateoverflow.in/exam/1064", scoutUrl);

        var testCustom = new ScheduledTestItem
        {
            Title = "Custom Mock Test",
            TestUrl = "https://myportal.com/exam/live",
            PortalUrl = "https://myportal.com/instructions"
        };
        string customScout = DashboardWindow.GetScoutPortalUrl(testCustom);
        Assert.Equal("https://myportal.com/instructions", customScout);
    }

    [Fact]
    public void TestArena_RescheduleCompletedTest_PreservesPdfAndAvoidsDuplicate()
    {
        var test = new ScheduledTestItem
        {
            Title = "CN #3 Hamming Codes and CRC",
            TestUrl = "https://gateoverflow.in/quiz/?exam_id=1062",
            PortalUrl = "https://gateoverflow.in",
            ScheduledTime = DateTime.Today.AddDays(-3).AddHours(10),
            State = TestState.Completed,
            Score = "23/25",
            Notes = "Revise CRC polynomials",
            ResultPdfPath = @"C:\Scorecards\CN3_Result.pdf",
            CompletedAt = DateTime.UtcNow.AddDays(-3)
        };
        _storage.AddScheduledTest(test);

        Assert.Single(_storage.GetScheduledTests());

        // Reschedule to Tomorrow (Unified Flow)
        DateTime baseDate = DateTime.Today.AddDays(1);
        test.ScheduledTime = new DateTime(baseDate.Year, baseDate.Month, baseDate.Day, test.ScheduledTime.Hour, test.ScheduledTime.Minute, 0);
        test.State = TestState.Scheduled;
        test.Score = null;
        test.CompletedAt = null;
        test.TestLaunched = false;
        test.PreFlightLaunched = false;
        // ResultPdfPath & Notes preserved
        _storage.UpdateScheduledTest(test);

        var allTests = _storage.GetScheduledTests();
        // Zero duplicate cards in storage!
        Assert.Single(allTests);

        var updated = allTests[0];
        Assert.Equal(TestState.Scheduled, updated.State);
        Assert.Null(updated.Score);
        Assert.Null(updated.CompletedAt);
        Assert.Equal(@"C:\Scorecards\CN3_Result.pdf", updated.ResultPdfPath);
        Assert.Equal("Revise CRC polynomials", updated.Notes);
        Assert.Equal(DateTime.Today.AddDays(1).AddHours(10), updated.ScheduledTime);
    }

    [Fact]
    public void TestArena_LockInTest_FreezesAndPermitsBailOutToPixieState()
    {
        var test = new ScheduledTestItem
        {
            Title = "Algorithms #1 Divide & Conquer",
            TestUrl = "https://gateoverflow.in/quiz/?exam_id=1090",
            ScheduledTime = DateTime.Today.AddHours(20),
            State = TestState.Scheduled
        };
        _storage.AddScheduledTest(test);

        // Take the Iron Oath
        test.IsLockedIn = true;
        _storage.UpdateScheduledTest(test);

        var retrieved = _storage.GetScheduledTests().First(t => t.Id == test.Id);
        Assert.True(retrieved.IsLockedIn);

        // Bail out
        retrieved.State = TestState.Forfeited;
        retrieved.Score = "What a Pixie";
        retrieved.CompletedAt = DateTime.UtcNow;
        _storage.UpdateScheduledTest(retrieved);

        var bailed = _storage.GetScheduledTests().First(t => t.Id == test.Id);
        Assert.Equal(TestState.Forfeited, bailed.State);
        Assert.Equal("What a Pixie", bailed.Score);
    }

    [Fact]
    public void TestArena_ExpiredLockedInTest_AutoTransitionsToPixie()
    {
        var pastLocked = new ScheduledTestItem
        {
            Title = "Compiler Design #2 Parsers",
            TestUrl = "https://gateoverflow.in/quiz/?exam_id=1100",
            ScheduledTime = DateTime.Today.AddDays(-2).AddHours(14),
            State = TestState.Scheduled,
            IsLockedIn = true
        };
        _storage.AddScheduledTest(pastLocked);

        // Simulate rollover
        var all = _storage.GetScheduledTests();
        var item = all.First(t => t.Id == pastLocked.Id);
        if (item.IsLockedIn && (item.State == TestState.Scheduled || item.State == TestState.PreFlight))
        {
            item.State = TestState.Forfeited;
            item.Score = "What a Pixie";
            item.CompletedAt = DateTime.UtcNow;
            _storage.UpdateScheduledTest(item);
        }

        var retrieved = _storage.GetScheduledTests().First(t => t.Id == pastLocked.Id);
        Assert.Equal(TestState.Forfeited, retrieved.State);
        Assert.Equal("What a Pixie", retrieved.Score);
    }

    [Fact]
    public void ExamScheduler_ProcessesPreflightAndIgnitionOnceAfterAReschedule()
    {
        DateTime scheduledTime = StorageService.GetStudyDate().AddHours(12);
        DateTime preflightTime = scheduledTime.AddMinutes(-15);
        var scheduler = new ExamScheduler(_storage);
        int preflights = 0;
        int ignitions = 0;
        scheduler.PreFlightDue += _ => preflights++;
        scheduler.IgnitionDue += _ => ignitions++;

        scheduler.Process(preflightTime, preflightTime.ToUniversalTime());
        var exam = new ScheduledTestItem { ScheduledTime = scheduledTime.AddDays(1) };
        _storage.AddScheduledTest(exam);
        scheduler.Process(preflightTime, preflightTime.ToUniversalTime());
        Assert.Equal(0, preflights);

        TestArenaCoordinator.RescheduleForDate(exam, scheduledTime);
        _storage.UpdateScheduledTest(exam);
        scheduler.Process(preflightTime, preflightTime.ToUniversalTime());
        scheduler.Process(preflightTime.AddMinutes(1), preflightTime.AddMinutes(1).ToUniversalTime());
        Assert.Equal(1, preflights);
        Assert.Equal(TestState.PreFlight, exam.State);

        scheduler.Process(scheduledTime, scheduledTime.ToUniversalTime());
        scheduler.Process(scheduledTime.AddMinutes(1), scheduledTime.AddMinutes(1).ToUniversalTime());
        Assert.Equal(1, ignitions);
        Assert.True(exam.TestLaunched);
    }

    [Fact]
    public void DeleteActiveScheduledTest_ClearsActiveExamId_AndHasValidActiveExamIsFalse()
    {
        var test = new ScheduledTestItem
        {
            Title = "Algorithms Mock",
            TestUrl = "https://example.com/algo",
            ScheduledTime = DateTime.Now
        };
        _storage.AddScheduledTest(test);
        Assert.True(_engine.StartExamAttempt(test.Id));
        Assert.True(_engine.HasValidActiveExam());

        Assert.True(_storage.DeleteScheduledTest(test.Id));
        Assert.Null(_storage.Data.ActiveScheduledTestId);
        Assert.False(_engine.HasValidActiveExam());
    }

    [Fact]
    public void StartExamAttempt_FromActiveOrPausedFlow_DoesNotCreditPriorFocusToExam()
    {
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 12, 4, 14, 0, 0, TimeSpan.Zero));
        var engine = new TimerEngine(_storage, clock);

        var test = new ScheduledTestItem
        {
            Title = "OS Full Mock",
            TestUrl = "https://example.com/os-mock",
            ScheduledTime = DateTime.Now
        };
        _storage.AddScheduledTest(test);

        // Work 10 minutes of casual Focus, then pause
        engine.StartFocus();
        clock.Advance(TimeSpan.FromMinutes(10));
        engine.PauseFocus();

        // Launch exam via StartExamAttempt -> must settle prior 10m as normal focus, NOT exam focus
        Assert.True(engine.StartExamAttempt(test.Id));
        var updated = _storage.GetScheduledTests().First(t => t.Id == test.Id);
        Assert.Equal(0, updated.ActualFocusDurationMs);
        Assert.Equal(TimerState.Focus, engine.CurrentState);
        Assert.Equal(test.Id, _storage.Data.ActiveScheduledTestId);

        // Advance 5 minutes in exam and finish
        clock.Advance(TimeSpan.FromMinutes(5));
        engine.FinishExamAttempt();

        updated = _storage.GetScheduledTests().First(t => t.Id == test.Id);
        Assert.InRange(updated.ActualFocusDurationMs, 4 * 60_000, 6 * 60_000);
    }

    [Fact]
    public void DisablingDriftTracking_ExitsHostageModeAndReconcilesActiveDriftToIdle()
    {
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 12, 4, 14, 0, 0, TimeSpan.Zero));
        _storage.Settings.DriftTrackingEnabled = true;
        _storage.Settings.AggressiveDriftAlertEnabled = true;
        _storage.Settings.FocusToBreakRatio = 5.0;
        var engine = new TimerEngine(_storage, clock);

        // Focus 5m -> earned 1m break -> advance 2m into Drift
        engine.StartFocus();
        clock.Advance(TimeSpan.FromMinutes(5));
        engine.TakeBreak();
        clock.Advance(TimeSpan.FromMinutes(2));
        engine.ProcessTick();

        Assert.Equal(TimerState.Drift, engine.CurrentState);
        Assert.True(engine.IsHostageModeActive);

        // Disable Drift tracking in Settings while hostage takeover is active
        _storage.Settings.DriftTrackingEnabled = false;
        Assert.False(engine.IsHostageModeActive);

        engine.ReconcileModuleSettings();
        Assert.Equal(TimerState.Idle, engine.CurrentState);
    }

}
