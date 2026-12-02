using System;
using System.IO;
using Flowmodoro.Models;
using Flowmodoro.Services;
using Xunit;

namespace Flowmodoro.Tests;

public class TimerEngineTests : IDisposable
{
    private readonly string _testDir;
    private readonly StorageService _storage;

    public TimerEngineTests()
    {
        _testDir = Path.Combine(Path.GetTempPath(), "FlowmodoroEngineTests_" + Guid.NewGuid().ToString("N"));
        _storage = new StorageService(_testDir);
        // Enable full power modules for the core Vault/Drift/TestArena engine regression suite
        _storage.Settings.VaultEnabled = true;
        _storage.Settings.DriftTrackingEnabled = true;
        _storage.Settings.AggressiveDriftAlertEnabled = true;
        _storage.Settings.TestArenaEnabled = true;
        _storage.SaveSettings();
    }

    public void Dispose()
    {
        if (Directory.Exists(_testDir))
        {
            try { Directory.Delete(_testDir, true); } catch { }
        }
    }

    [Fact]
    public void TimerEngine_StartFocus_TransitionsToFocus()
    {
        var engine = new TimerEngine(_storage);
        bool stateChanged = false;
        engine.StateChanged += () => stateChanged = true;

        engine.StartFocus();

        Assert.True(stateChanged);
        Assert.Equal(TimerState.Focus, engine.CurrentState);
    }

    [Fact]
    public void TimerEngine_TakeBreak_CalculatesRatioAndTransitions()
    {
        _storage.Settings.FocusToBreakRatio = 5.0;
        var clock = new ManualTimeProvider(DateTimeOffset.UtcNow);
        var engine = new TimerEngine(_storage, clock);
        engine.StartFocus();
        clock.Advance(TimeSpan.FromMinutes(5));

        engine.TakeBreak();

        Assert.Equal(TimerState.Break, engine.CurrentState);
        Assert.Equal(60_000, engine.GetRemainingBreakMs());
    }

    [Fact]
    public void TimerEngine_EndBreakEarly_BanksToVault()
    {
        _storage.Settings.FocusToBreakRatio = 5.0;
        var clock = new ManualTimeProvider(DateTimeOffset.UtcNow);
        var engine = new TimerEngine(_storage, clock);
        engine.StartFocus();
        clock.Advance(TimeSpan.FromMinutes(5));
        engine.TakeBreak();
        clock.Advance(TimeSpan.FromSeconds(20));

        engine.EndBreakEarly();

        Assert.Equal(TimerState.Idle, engine.CurrentState);
        Assert.Equal(40_000, _storage.Data.VaultBalanceMs);
    }

    [Fact]
    public void TimerEngine_SettleOvertime_AbsorbedByVaultOnReset()
    {
        var engine = new TimerEngine(_storage);
        _storage.AddVaultBalance(600000); // 10 mins

        // Simulate 3 mins overtime (180,000 ms)
        engine.SimulateDriftForTesting(180000);
        Assert.Equal(TimerState.Drift, engine.CurrentState);

        engine.Reset();

        Assert.Equal(TimerState.Idle, engine.CurrentState);
        Assert.Equal(420000, _storage.Data.VaultBalanceMs); // 7 mins left
        Assert.Empty(_storage.Data.Sessions); // 0 drift logged
    }

    [Fact]
    public void TimerEngine_SettleOvertime_PartialVaultDeductionOnStartFocus()
    {
        var engine = new TimerEngine(_storage);
        _storage.AddVaultBalance(120000); // 2 mins

        // Simulate 5 mins overtime (300,000 ms)
        engine.SimulateDriftForTesting(300000);

        engine.StartFocus();

        Assert.Equal(TimerState.Focus, engine.CurrentState);
        Assert.Equal(0, _storage.Data.VaultBalanceMs); // Vault emptied
        Assert.Single(_storage.Data.Sessions); // Unabsorbed drift logged
        Assert.True(_storage.Data.Sessions[0].DriftDurationMs >= 180000);
    }

    [Fact]
    public void TimerEngine_SettleOvertime_FullDriftLoggedWhenVaultEmpty()
    {
        var engine = new TimerEngine(_storage);
        Assert.Equal(0, _storage.Data.VaultBalanceMs);

        // Simulate 2 mins overtime
        engine.SimulateDriftForTesting(120000);

        engine.Reset();

        Assert.Equal(TimerState.Idle, engine.CurrentState);
        Assert.Single(_storage.Data.Sessions);
        Assert.True(_storage.Data.Sessions[0].DriftDurationMs >= 120000);
    }

    [Fact]
    public void TimerEngine_DriftAccumulatesInDailyStats()
    {
        var engine = new TimerEngine(_storage);
        string todayKey = StorageService.GetStudyDateKey();

        // Simulate 15 mins drift (900,000 ms)
        engine.SimulateDriftForTesting(900000);
        engine.Reset();

        Assert.True(_storage.Data.DailyStats.ContainsKey(todayKey));
        Assert.True(_storage.Data.DailyStats[todayKey].DriftMs >= 900000);

        // Format check matching HUD and Dashboard format
        TimeSpan ts = TimeSpan.FromMilliseconds(_storage.Data.DailyStats[todayKey].DriftMs);
        string formatted = ts.TotalHours >= 1 ? $"{(int)ts.TotalHours}h {ts.Minutes}m" : $"{ts.Minutes}m";
        Assert.Equal("15m", formatted);
    }

    [Fact]
    public void TimerEngine_InitialState_IsIdleAtZero()
    {
        var engine = new TimerEngine(_storage);
        Assert.Equal(TimerState.Idle, engine.CurrentState);
        Assert.Equal("00:00", engine.GetFormattedDisplayTime());
        Assert.Equal(0, engine.GetCurrentFocusMs());
    }

    [Fact]
    public void AppSettings_StartupSettings_DefaultAndPersist()
    {
        string freshDir = Path.Combine(Path.GetTempPath(), "FlowmodoroFreshStartup_" + Guid.NewGuid().ToString("N"));
        try
        {
            var fresh = new StorageService(freshDir);
            Assert.False(fresh.Settings.StartWithWindows);
            Assert.False(fresh.Settings.AutoUnrollTasks);

            fresh.Settings.StartWithWindows = true;
            fresh.Settings.AutoUnrollTasks = true;
            fresh.SaveSettings();

            var reloaded = new StorageService(freshDir);
            Assert.True(reloaded.Settings.StartWithWindows);
            Assert.True(reloaded.Settings.AutoUnrollTasks);
        }
        finally
        {
            if (Directory.Exists(freshDir))
            {
                try { Directory.Delete(freshDir, true); } catch { }
            }
        }
    }

    [Fact]
    public void TimerEngine_MinimalMode_BreakExpiryReturnsToIdleAndDoesNotBankVault()
    {
        string freshDir = Path.Combine(Path.GetTempPath(), "FlowmodoroMinimal_" + Guid.NewGuid().ToString("N"));
        try
        {
            var storage = new StorageService(freshDir);
            Assert.False(storage.Settings.VaultEnabled);
            Assert.False(storage.Settings.DriftTrackingEnabled);

            var clock = new ManualTimeProvider(new DateTimeOffset(2026, 11, 24, 14, 0, 0, TimeSpan.Zero));
            var engine = new TimerEngine(storage, clock);
            bool breakFinishedFired = false;
            engine.BreakFinished += () => breakFinishedFired = true;

            engine.StartFocus();
            clock.Advance(TimeSpan.FromMinutes(5));
            engine.TakeBreak();
            Assert.Equal(TimerState.Break, engine.CurrentState);

            // Break expires -> plays BreakFinished sound and returns cleanly to Idle (no Drift)
            clock.Advance(TimeSpan.FromSeconds(65));
            engine.ProcessTick();

            Assert.True(breakFinishedFired);
            Assert.Equal(TimerState.Idle, engine.CurrentState);
            Assert.False(engine.IsHostageModeActive);
            Assert.Equal(0, storage.Data.VaultBalanceMs);

            // Stopping a Focus session in Minimal Mode logs Focus without adding Vault balance
            engine.StartFocus();
            clock.Advance(TimeSpan.FromMinutes(5));
            engine.Reset();
            Assert.Equal(TimerState.Idle, engine.CurrentState);
            Assert.Equal(0, storage.Data.VaultBalanceMs);
            Assert.Equal(600_000, storage.GetTodayFocusMs(StorageService.GetStudyDateKey(clock.GetLocalNow().DateTime)));
        }
        finally
        {
            if (Directory.Exists(freshDir))
            {
                try { Directory.Delete(freshDir, true); } catch { }
            }
        }
    }

    [Fact]
    public void TimerEngine_SideDriftVsCenterScreenDrift_RespectsAggressiveDriftAlertToggle()
    {
        string freshDir = Path.Combine(Path.GetTempPath(), "FlowmodoroSideDrift_" + Guid.NewGuid().ToString("N"));
        try
        {
            var storage = new StorageService(freshDir);
            storage.Settings.DriftTrackingEnabled = true;
            storage.Settings.AggressiveDriftAlertEnabled = false;

            var clock = new ManualTimeProvider(new DateTimeOffset(2026, 11, 24, 14, 0, 0, TimeSpan.Zero));
            var engine = new TimerEngine(storage, clock);

            engine.StartFocus();
            clock.Advance(TimeSpan.FromMinutes(5));
            engine.TakeBreak();
            clock.Advance(TimeSpan.FromSeconds(65));
            engine.ProcessTick();

            // Side Drift: enters Drift state, but center-screen hostage mode stays OFF
            Assert.Equal(TimerState.Drift, engine.CurrentState);
            Assert.False(engine.IsHostageModeActive);
            Assert.Equal(1.0, engine.GetHostageScaleMultiplier());

            // Enabling Aggressive Center-Screen Drift immediately activates Hostage Mode
            storage.Settings.AggressiveDriftAlertEnabled = true;
            Assert.True(engine.IsHostageModeActive);
        }
        finally
        {
            if (Directory.Exists(freshDir))
            {
                try { Directory.Delete(freshDir, true); } catch { }
            }
        }
    }

    [Fact]
    public void TimerEngine_ResetDuringFocus_AtLeast60s_SavesFocusAndBanksEarnedBreak()
    {
        _storage.Settings.FocusToBreakRatio = 5.0;
        var engine = new TimerEngine(_storage);

        // Simulate 10m focus (600,000 ms) -> earns 2m break (120,000 ms)
        engine.SimulateFocusForTesting(600_000);
        engine.Reset();

        Assert.Equal(TimerState.Idle, engine.CurrentState);
        Assert.Single(_storage.Data.Sessions);
        Assert.Equal(600_000, _storage.GetTodayFocusMs());
        Assert.Equal(120_000, _storage.Data.VaultBalanceMs);
    }

    [Fact]
    public void TimerEngine_ResetDuringFocus_Under60s_DiscardsAccidentalSession()
    {
        var engine = new TimerEngine(_storage);

        // Simulate 30s focus (30,000 ms < 60s threshold)
        engine.SimulateFocusForTesting(30_000);
        engine.Reset();

        Assert.Equal(TimerState.Idle, engine.CurrentState);
        Assert.Empty(_storage.Data.Sessions);
        Assert.Equal(0, _storage.GetTodayFocusMs());
        Assert.Equal(0, _storage.Data.VaultBalanceMs);
    }

    [Fact]
    public void TimerEngine_AccurateBreakAccounting_NoDoubleCountingOnEndBreakEarly()
    {
        _storage.Settings.FocusToBreakRatio = 5.0;
        _storage.Settings.FirstBloodEnabled = false;
        var engine = new TimerEngine(_storage);

        // 10m focus -> 2m (120,000 ms) allocated break
        engine.SimulateFocusForTesting(600_000);
        engine.TakeBreak();

        string todayKey = StorageService.GetStudyDateKey();
        // Before break is consumed, BreakMs is 0 (not prematurely 120,000)
        Assert.Equal(0, _storage.Data.DailyStats[todayKey].BreakMs);

        // Simulate 30s consumed, 90s remaining on the 120s break
        engine.SimulateBreakForTesting(120_000, 90_000, _storage.Data.Sessions[0].Id);
        engine.EndBreakEarly();

        long loggedBreak = _storage.Data.DailyStats[todayKey].BreakMs;
        long bankedVault = _storage.Data.VaultBalanceMs;

        // Consumed (~30s) + Banked (~90s) equals total 120s break without double-counting
        Assert.InRange(loggedBreak, 29_000, 31_000);
        Assert.InRange(bankedVault, 89_000, 91_000);
        Assert.InRange(loggedBreak + bankedVault, 119_500, 120_500);
    }

    [Fact]
    public void TimerEngine_EndBreakEarly_Over60Minutes_FormatsHoursAndMinutes()
    {
        Assert.Equal("1h 15m", TimerEngine.FormatMinutes(4_500_000));

        var engine = new TimerEngine(_storage);
        string? toastMsg = null;
        engine.NotificationRequested += (title, msg) => toastMsg = msg;

        // 75m 30s remaining break (4,530,000 ms) so 1ms elapsed still has 1h 15m
        engine.SimulateBreakForTesting(4_530_000, 4_530_000);
        engine.EndBreakEarly();

        Assert.NotNull(toastMsg);
        Assert.Contains("1h 15m", toastMsg);
    }

    [Fact]
    public void TimerEngine_WithdrawVaultDuringBreak_IncludesWithdrawnBreakWhenBreakExpires()
    {
        _storage.AddVaultBalance(300_000); // 5m in vault
        var engine = new TimerEngine(_storage);

        // Start with 1m break, withdraw 5m -> 6m total allocated break
        engine.SimulateBreakForTesting(60_000, 10);
        bool withdrawn = engine.WithdrawVault(300_000);
        Assert.True(withdrawn);
        Assert.Equal(0, _storage.Data.VaultBalanceMs);

        // Simulate expiration of the break
        engine.SimulateBreakForTesting(360_000, -100);
        engine.ProcessTick();

        Assert.Equal(TimerState.Drift, engine.CurrentState);
        string todayKey = StorageService.GetStudyDateKey();
        Assert.Equal(360_000, _storage.Data.DailyStats[todayKey].BreakMs);
    }

    [Fact]
    public void TimerEngine_FirstBloodProtocol_Before10AmAwards1HourVaultBonusStrictlyOncePerDay()
    {
        _storage.Settings.FocusToBreakRatio = 5.0;
        _storage.Settings.FirstBloodEnabled = true;
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 11, 24, 8, 30, 0, TimeSpan.Zero));
        var engine = new TimerEngine(_storage, clock);

        bool firstBloodFired = false;
        engine.FirstBloodUnlocked += () => firstBloodFired = true;

        Assert.False(engine.IsFirstBloodUnlocked);
        Assert.Equal(3_600_000, StorageService.FirstBloodBonusVaultMs); // 1 hour

        // 1. 8m focus session (< 15m threshold) -> does not unlock First Blood yet
        engine.SimulateFocusForTesting(8 * 60 * 1000);
        engine.TakeBreak();
        Assert.False(engine.IsFirstBloodUnlocked);
        Assert.False(firstBloodFired);
        Assert.Equal(0, _storage.Data.VaultBalanceMs);

        // 2. Another 7m focus session (total 15m = 900,000 ms) before 10:00 AM -> unlocks First Blood & awards +1h (3,600,000 ms) Vault bonus!
        engine.SimulateFocusForTesting(7 * 60 * 1000);
        engine.TakeBreak();

        Assert.True(engine.IsFirstBloodUnlocked);
        Assert.True(firstBloodFired);
        Assert.Equal(3_600_000, _storage.Data.VaultBalanceMs);

        // 3. Subsequent focus session on same study day strictly does NOT award bonus a second time
        firstBloodFired = false;
        engine.SimulateFocusForTesting(20 * 60 * 1000);
        engine.TakeBreak();
        Assert.False(firstBloodFired);
        Assert.Equal(3_600_000, _storage.Data.VaultBalanceMs);
    }

    [Fact]
    public void TimerEngine_FirstBloodProtocol_After10AmUnlocksWithout1HourVaultBonus()
    {
        _storage.Settings.FocusToBreakRatio = 5.0;
        _storage.Settings.FirstBloodEnabled = true;
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 11, 24, 11, 15, 0, TimeSpan.Zero));
        var engine = new TimerEngine(_storage, clock);

        engine.SimulateFocusForTesting(15 * 60 * 1000);
        engine.TakeBreak();

        Assert.True(engine.IsFirstBloodUnlocked);
        Assert.Equal(0, _storage.Data.VaultBalanceMs); // Missed 10:00 AM window -> 0 bonus
    }

    [Fact]
    public void TimerEngine_NonNeutralMode_PreventsIdleAndForcesBreakFromFocus()
    {
        _storage.Settings.NonNeutralModeEnabled = true;
        var engine = new TimerEngine(_storage);

        // 1. Enforcing Non-Neutral Mode while Idle immediately transitions to Drift
        engine.EnforceNonNeutralMode();
        Assert.Equal(TimerState.Drift, engine.CurrentState);

        // 2. Starting Focus and attempting Reset() forces a transition to Break instead of Idle
        engine.StartFocus();
        Assert.Equal(TimerState.Focus, engine.CurrentState);
        engine.SimulateFocusForTesting(300_000);
        engine.Reset();
        Assert.Equal(TimerState.Break, engine.CurrentState);

        // 3. Ending Break early banks remaining break to Vault and immediately starts Focus instead of Idle
        engine.SimulateBreakForTesting(60_000, 30_000);
        engine.EndBreakEarly();
        Assert.Equal(TimerState.Focus, engine.CurrentState);
        Assert.True(_storage.Data.VaultBalanceMs > 0);

        // 4. Starting Break from Vault while in Drift transitions to Break
        engine.StartDrift();
        Assert.Equal(TimerState.Drift, engine.CurrentState);
        Assert.True(engine.StartOrExtendBreakFromVault(30_000));
        Assert.Equal(TimerState.Break, engine.CurrentState);
    }

    [Fact]
    public void TimerEngine_FirstBlood_DiscardedShortSessionDoesNotPrematurelyUnlockFirstBlood()
    {
        _storage.Settings.FocusToBreakRatio = 5.0;
        _storage.Settings.FirstBloodEnabled = true;
        var engine = new TimerEngine(_storage);

        // 14m30s saved focus session
        engine.SimulateFocusForTesting(870_000);
        engine.TakeBreak();
        engine.EndBreakEarly();
        Assert.False(engine.IsFirstBloodUnlocked);

        // Accidental 30s focus (< 60s minimum save threshold) followed by Reset
        engine.SimulateFocusForTesting(30_000);
        engine.ProcessTick();
        engine.Reset();

        // Must NOT have unlocked First Blood since the 30s session was discarded!
        Assert.False(engine.IsFirstBloodUnlocked);
        Assert.Equal(870_000, _storage.GetTodayFocusMs());
    }

    [Fact]
    public void TimerEngine_UnstartedCounter_PausesDuringFocusAndBreak()
    {
        var clock = new ManualTimeProvider(DateTimeOffset.UtcNow);
        var engine = new TimerEngine(_storage, clock);

        clock.Advance(TimeSpan.FromSeconds(40));
        engine.StartFocus();
        clock.Advance(TimeSpan.FromSeconds(80));
        Assert.Equal(40_000, engine.GetUnstartedDurationMs());

        engine.TakeBreak();
        clock.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal(40_000, engine.GetUnstartedDurationMs());

        engine.Reset();
        clock.Advance(TimeSpan.FromSeconds(50));
        Assert.Equal(90_000, engine.GetUnstartedDurationMs());
    }

    [Fact]
    public void TimerEngine_ResetDuringBreak_RefundsUnconsumedVaultWithdrawal()
    {
        _storage.AddVaultBalance(300_000); // 5m in vault
        var engine = new TimerEngine(_storage);

        // 1m earned break + 5m withdrawn from vault = 6m total break
        engine.SimulateBreakForTesting(60_000, 60_000);
        Assert.True(engine.WithdrawVault(300_000));
        Assert.Equal(0, _storage.Data.VaultBalanceMs);

        // Reset immediately during break -> unconsumed 5m vault withdrawal is refunded back to the Vault
        engine.Reset();
        Assert.InRange(_storage.Data.VaultBalanceMs, 299_000, 300_000);
    }

    [Fact]
    public void TimerEngine_StartFocusDuringBreak_BanksRemainingBreakToVault()
    {
        var engine = new TimerEngine(_storage);
        engine.SimulateBreakForTesting(120_000, 90_000);

        engine.StartFocus();

        Assert.Equal(TimerState.Focus, engine.CurrentState);
        Assert.InRange(_storage.Data.VaultBalanceMs, 89_000, 91_000);
    }

    [Fact]
    public void TimerEngine_MicroCommitmentProgress_TracksFirst5MinutesOfFlow()
    {
        var engine = new TimerEngine(_storage);
        Assert.Equal(0.0, engine.GetMicroCommitmentProgress());

        // 2.5 minutes into Flow -> 50% progress
        engine.SimulateFocusForTesting(150_000);
        Assert.Equal(0.5, engine.GetMicroCommitmentProgress(), 2);

        // 5 minutes into Flow -> 100% progress
        engine.SimulateFocusForTesting(300_000);
        Assert.Equal(1.0, engine.GetMicroCommitmentProgress(), 2);

        // 10 minutes into Flow -> clamped at 1.0
        engine.SimulateFocusForTesting(600_000);
        Assert.Equal(1.0, engine.GetMicroCommitmentProgress(), 2);
    }

    [Fact]
    public void TimerEngine_HandleSystemSuspend_SettlesBreakAndBanksRemainingToVault()
    {
        var engine = new TimerEngine(_storage);
        // 5m allocated break, 3m remaining when PC goes to sleep
        engine.SimulateBreakForTesting(300_000, 180_000);

        engine.HandleSystemSuspend();

        Assert.Equal(TimerState.Idle, engine.CurrentState);
        string todayKey = StorageService.GetStudyDateKey();
        Assert.InRange(_storage.Data.DailyStats[todayKey].BreakMs, 119_000, 121_000);
        Assert.InRange(_storage.Data.VaultBalanceMs, 179_000, 181_000);
    }

    [Fact]
    public void TimerEngine_GetBreakProgress_TracksRemainingBreakRatio()
    {
        var engine = new TimerEngine(_storage);
        Assert.Equal(0.0, engine.GetBreakProgress());

        // Simulate 2m allocated break with 90s remaining (75% remaining)
        engine.SimulateBreakForTesting(120_000, 90_000);
        Assert.Equal(0.75, engine.GetBreakProgress(), 2);

        // Simulate 2m allocated break with 60s remaining (50% remaining)
        engine.SimulateBreakForTesting(120_000, 60_000);
        Assert.Equal(0.50, engine.GetBreakProgress(), 2);

        // Reset returns progress to 0.0
        engine.Reset();
        Assert.Equal(0.0, engine.GetBreakProgress());
    }

    [Fact]
    public void TimerEngine_UsesElapsedTimeAcrossPauseAndWallClockChanges()
    {
        _storage.Settings.FirstBloodEnabled = false;
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 11, 24, 8, 0, 0, TimeSpan.Zero));
        var engine = new TimerEngine(_storage, clock);

        engine.StartFocus();
        clock.Advance(TimeSpan.FromMinutes(2));
        engine.PauseFocus();
        clock.Advance(TimeSpan.FromHours(1));
        clock.AdjustWallClock(TimeSpan.FromHours(-2));
        Assert.Equal(120_000, engine.GetCurrentFocusMs());

        engine.ResumeFocus();
        clock.Advance(TimeSpan.FromMinutes(3));
        Assert.Equal(300_000, engine.GetCurrentFocusMs());
        engine.TakeBreak();
        Assert.Equal(60_000, engine.GetRemainingBreakMs());

        clock.AdjustWallClock(TimeSpan.FromHours(3));
        clock.Advance(TimeSpan.FromSeconds(65));
        engine.ProcessTick();
        Assert.Equal(TimerState.Drift, engine.CurrentState);
        Assert.Equal(5_000, engine.GetCurrentDriftMs());
    }

    [Fact]
    public void TimerEngine_StudyDayBoundaryRollsOnceAndKeepsAnActiveSessionsDate()
    {
        _storage.Settings.FirstBloodEnabled = false;
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 11, 24, 3, 59, 0, TimeSpan.Zero));
        var engine = new TimerEngine(_storage, clock);
        _storage.CheckAndPerformTodoRollover("2026-11-23");
        _storage.SetMeltdownState(true, null);
        int rollovers = 0;
        engine.StudyDayChanged += () => rollovers++;

        engine.StartFocus();
        clock.Advance(TimeSpan.FromMinutes(2));

        Assert.True(engine.ProcessStudyDay());
        Assert.False(engine.ProcessStudyDay());
        Assert.Equal(1, rollovers);
        Assert.Equal("2026-11-24", _storage.Data.LastTodoRolloverDate);
        Assert.False(_storage.Data.IsReactorMeltdownActive);
        Assert.Equal(clock.GetUtcNow().UtcDateTime, engine.WakeTimeUtc);
        Assert.Equal(TimerState.Focus, engine.CurrentState);

        engine.HandleSystemSuspend();

        var session = Assert.Single(_storage.Data.Sessions);
        Assert.Equal("2026-11-23", session.StudyDateKey);
        Assert.Equal(120_000, _storage.Data.DailyStats["2026-11-23"].FocusMs);
        Assert.Equal(TimerState.Idle, engine.CurrentState);
    }

}

