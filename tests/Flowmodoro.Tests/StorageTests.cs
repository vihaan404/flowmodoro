using System;
using System.IO;
using Flowmodoro.Models;
using Flowmodoro.Services;
using Xunit;

namespace Flowmodoro.Tests;

public class StorageTests : IDisposable
{
    private readonly string _testDir;

    public StorageTests()
    {
        _testDir = Path.Combine(Path.GetTempPath(), "FlowmodoroTests_" + Guid.NewGuid().ToString("N"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_testDir))
        {
            try { Directory.Delete(_testDir, true); } catch { }
        }
    }

    [Fact]
    public void StorageService_InitializesDefaultsAndSaves()
    {
        var storage = new StorageService(_testDir);
        Assert.NotNull(storage.Settings);
        Assert.Equal(0.25, storage.Settings.IdleOpacity);
        Assert.Equal(5.0, storage.Settings.FocusToBreakRatio);
        Assert.Equal("Stay in flow", storage.Settings.MotivationText);
        Assert.Equal(0, storage.Data.VaultBalanceMs);

        // Test modify and reload
        storage.Settings.IdleOpacity = 0.5;
        storage.Settings.MotivationText = "Deep work only";
        storage.SaveSettings();

        var reloaded = new StorageService(_testDir);
        Assert.Equal(0.5, reloaded.Settings.IdleOpacity);
        Assert.Equal("Deep work only", reloaded.Settings.MotivationText);
    }

    [Fact]
    public void DeferredSettingsSave_FlushesLatestEditsAndSkipsAnAlreadySavedRevision()
    {
        var storage = new StorageService(_testDir);
        var pending = new SettingsSaveDebouncer(storage);
        string file = Path.Combine(_testDir, "settings.json");
        long initialRevision = storage.SettingsRevision;
        string original = File.ReadAllText(file);

        storage.Settings.Volume = 0.2;
        pending.RequestSave();
        storage.Settings.Volume = 0.4;
        pending.RequestSave();
        storage.Settings.MotivationText = "Back to flow";
        pending.RequestSave();

        Assert.Equal(original, File.ReadAllText(file));
        pending.Flush();
        Assert.Equal(initialRevision + 1, storage.SettingsRevision);
        var reloaded = new StorageService(_testDir);
        Assert.Equal(0.4, reloaded.Settings.Volume);
        Assert.Equal("Back to flow", reloaded.Settings.MotivationText);

        storage.Settings.Volume = 0.6;
        pending.RequestSave();
        storage.SaveSettings();
        pending.Flush();
        Assert.Equal(initialRevision + 2, storage.SettingsRevision);
    }

    [Fact]
    public void Vault_DepositAndWithdraw_WorksCorrectly()
    {
        var storage = new StorageService(_testDir);
        storage.AddVaultBalance(600000); // 10 mins

        Assert.Equal(600000, storage.Data.VaultBalanceMs);

        bool success = storage.TryWithdrawVault(300000, out long withdrawn);
        Assert.True(success);
        Assert.Equal(300000, withdrawn);
        Assert.Equal(300000, storage.Data.VaultBalanceMs);

        // Withdraw more than remaining
        bool partialSuccess = storage.TryWithdrawVault(500000, out long actualWithdrawn);
        Assert.True(partialSuccess);
        Assert.Equal(300000, actualWithdrawn);
        Assert.Equal(0, storage.Data.VaultBalanceMs);

        // Try withdrawing from empty vault
        bool fail = storage.TryWithdrawVault(10000, out long zero);
        Assert.False(fail);
        Assert.Equal(0, zero);
    }

    [Fact]
    public void RecordSession_UpdatesDailyStatsAndHistory()
    {
        var storage = new StorageService(_testDir);
        storage.RecordSession(1500000, 300000, 60000, 5.0); // 25m focus, 5m break, 1m drift

        Assert.Single(storage.Data.Sessions);
        string todayKey = StorageService.GetStudyDateKey();
        Assert.True(storage.Data.DailyStats.ContainsKey(todayKey));

        var daily = storage.Data.DailyStats[todayKey];
        Assert.Equal(1500000, daily.FocusMs);
        Assert.Equal(300000, daily.BreakMs);
        Assert.Equal(60000, daily.DriftMs);
        Assert.True(daily.EfficiencyPercent > 80.0);
    }

    [Theory]
    [InlineData(600_000L, 180_000L, 180_000L, 0L, 420_000L)]
    [InlineData(120_000L, 300_000L, 120_000L, 180_000L, 0L)]
    [InlineData(0L, 120_000L, 0L, 120_000L, 0L)]
    public void DriftSettlement_PersistsVaultDebitAndUncoveredDriftTogether(long vaultMs, long driftMs,
        long expectedAbsorbedMs, long expectedLoggedMs, long expectedVaultMs)
    {
        var storage = new StorageService(_testDir);
        storage.AddVaultBalance(vaultMs);
        long revision = storage.DataRevision;
        var now = DateTime.UtcNow;
        string studyDate = StorageService.GetStudyDateKey(now);

        var result = storage.CommitDriftSettlement(driftMs, 5.0, studyDate, now);

        Assert.Equal((expectedAbsorbedMs, expectedLoggedMs), result);
        Assert.Equal(revision + 1, storage.DataRevision);
        var reloaded = new StorageService(_testDir);
        Assert.Equal(expectedVaultMs, reloaded.Data.VaultBalanceMs);
        if (expectedLoggedMs == 0)
        {
            Assert.Empty(reloaded.Data.Sessions);
        }
        else
        {
            Assert.Equal(expectedLoggedMs, Assert.Single(reloaded.Data.Sessions).DriftDurationMs);
            Assert.Equal(expectedLoggedMs, reloaded.Data.DailyStats[studyDate].DriftMs);
        }
    }

    [Fact]
    public void StudyDateKey_LateNightBefore4Am_CountsTowardPreviousStudyDay()
    {
        var lateNight = new DateTime(2026, 10, 12, 2, 30, 0, DateTimeKind.Local);
        var afterRollover = new DateTime(2026, 10, 12, 4, 0, 0, DateTimeKind.Local);

        Assert.Equal("2026-10-11", StorageService.GetStudyDateKey(lateNight));
        Assert.Equal("2026-10-12", StorageService.GetStudyDateKey(afterRollover));
    }

    [Fact]
    public void AppSettings_WorkflowAndAntiProcrastinationFlags_PersistCorrectly()
    {
        var storage = new StorageService(_testDir);
        Assert.Equal(AppSettings.CurrentSettingsSchemaVersion, storage.Settings.SettingsSchemaVersion);
        Assert.True(storage.Settings.PinTopTaskInFlow);
        Assert.False(storage.Settings.FirstBloodEnabled);
        Assert.True(storage.Settings.MicroCommitmentBarEnabled);
        Assert.False(storage.Settings.VaultEnabled);
        Assert.False(storage.Settings.DriftTrackingEnabled);
        Assert.False(storage.Settings.AggressiveDriftAlertEnabled);
        Assert.False(storage.Settings.TestArenaEnabled);

        storage.Settings.PinTopTaskInFlow = false;
        storage.Settings.FirstBloodEnabled = true;
        storage.Settings.MicroCommitmentBarEnabled = false;
        storage.Settings.VaultEnabled = true;
        storage.Settings.DriftTrackingEnabled = true;
        storage.Settings.AggressiveDriftAlertEnabled = true;
        storage.Settings.TestArenaEnabled = true;
        storage.SaveSettings();

        var reloaded = new StorageService(_testDir);
        Assert.False(reloaded.Settings.PinTopTaskInFlow);
        Assert.True(reloaded.Settings.FirstBloodEnabled);
        Assert.False(reloaded.Settings.MicroCommitmentBarEnabled);
        Assert.True(reloaded.Settings.VaultEnabled);
        Assert.True(reloaded.Settings.DriftTrackingEnabled);
        Assert.True(reloaded.Settings.AggressiveDriftAlertEnabled);
        Assert.True(reloaded.Settings.TestArenaEnabled);
    }

    [Fact]
    public void StorageService_LegacySettingsJson_MigratesToPreservePowerModulesWithoutOverwritingUserPrefs()
    {
        Directory.CreateDirectory(_testDir);
        string settingsPath = Path.Combine(_testDir, "settings.json");
        File.WriteAllText(settingsPath, """
        {
          "IdleOpacity": 0.35,
          "FocusToBreakRatio": 4.0,
          "StartWithWindows": true,
          "AutoUnrollTasks": true,
          "FirstBloodEnabled": true,
          "MotivationText": "{gate_days} days till gate"
        }
        """);

        var storage = new StorageService(_testDir);

        Assert.Equal(AppSettings.CurrentSettingsSchemaVersion, storage.Settings.SettingsSchemaVersion);
        Assert.True(storage.Settings.VaultEnabled);
        Assert.True(storage.Settings.DriftTrackingEnabled);
        Assert.True(storage.Settings.AggressiveDriftAlertEnabled);
        Assert.True(storage.Settings.TestArenaEnabled);
        Assert.True(storage.Settings.StartWithWindows);
        Assert.True(storage.Settings.AutoUnrollTasks);
        Assert.True(storage.Settings.FirstBloodEnabled);
        Assert.Equal(0.35, storage.Settings.IdleOpacity);
        Assert.Equal(4.0, storage.Settings.FocusToBreakRatio);
        Assert.Equal("{gate_days} days till gate", storage.Settings.MotivationText);

        // User can later turn a module off and have it stay off across reloads
        storage.Settings.TestArenaEnabled = false;
        storage.SaveSettings();

        var reloaded = new StorageService(_testDir);
        Assert.False(reloaded.Settings.TestArenaEnabled);
        Assert.True(reloaded.Settings.VaultEnabled);
    }

    [Fact]
    public void AppSettings_FormatMotivationalText_InterpolatesGateDaysAndHandlesEdgeCases()
    {
        // Reference date: 100 days before 2027-02-06 (which is 2026-10-29)
        var refDate = new DateTime(2026, 10, 29, 10, 0, 0, DateTimeKind.Local);
        string formatted = AppSettings.FormatMotivationalText("{gate_days} days left for GATE 2027.", refDate);
        Assert.Equal("100 days left for GATE 2027.", formatted);

        // Case-insensitive token replacement
        string upperFormatted = AppSettings.FormatMotivationalText("T-minus {GATE_DAYS}d", refDate);
        Assert.Equal("T-minus 100d", upperFormatted);

        // Clamped to 0 after target date
        var afterGate = new DateTime(2027, 3, 1, 12, 0, 0, DateTimeKind.Local);
        Assert.Equal("0 days left", AppSettings.FormatMotivationalText("{gate_days} days left", afterGate));

        // Null or whitespace returns empty string so UI can hide the subtitle when cleared
        Assert.Equal(string.Empty, AppSettings.FormatMotivationalText(null, refDate));
        Assert.Equal(string.Empty, AppSettings.FormatMotivationalText("   ", refDate));
    }

    [Fact]
    public void StorageService_ResetTodayDrift_ClearsDailyDriftAndSessionDriftAndPersists()
    {
        var storage = new StorageService(_testDir);
        string todayKey = StorageService.GetStudyDateKey();

        // Record a session with 25m focus, 5m break, and 4m (240,000 ms) drift
        storage.RecordSession(1_500_000, 300_000, 240_000, 5.0);
        Assert.Equal(240_000, storage.Data.DailyStats[todayKey].DriftMs);

        // Reset today's drift
        storage.ResetTodayDrift();
        Assert.Equal(0, storage.Data.DailyStats[todayKey].DriftMs);
        Assert.Equal("0m", storage.Data.DailyStats[todayKey].FormattedDrift);
        Assert.All(storage.Data.Sessions, s => Assert.Equal(0, s.DriftDurationMs));

        // Verify persistence after reload
        var reloaded = new StorageService(_testDir);
        Assert.Equal(0, reloaded.Data.DailyStats[todayKey].DriftMs);
        Assert.Equal(1_500_000, reloaded.GetTodayFocusMs());
    }

    [Fact]
    public void StorageService_TrimTodayFocus_DeductsFromDailyFocusAndRecentSessions()
    {
        var storage = new StorageService(_testDir);
        string todayKey = StorageService.GetStudyDateKey();

        // Record a session with 45m focus (2,700,000 ms)
        storage.RecordSession(2_700_000, 300_000, 0, 5.0);
        Assert.Equal(2_700_000, storage.GetTodayFocusMs());

        // Trim 15 minutes (900,000 ms)
        bool success = storage.TrimTodayFocus(900_000);
        Assert.True(success);
        Assert.Equal(1_800_000, storage.GetTodayFocusMs());
        Assert.Equal("30m 0s", storage.Data.DailyStats[todayKey].FormattedFocus);

        // Verify session was also trimmed
        Assert.Equal(1_800_000, storage.Data.Sessions[0].FocusDurationMs);

        // Verify persistence
        var reloaded = new StorageService(_testDir);
        Assert.Equal(1_800_000, reloaded.GetTodayFocusMs());
        Assert.Equal(1_800_000, reloaded.Data.Sessions[0].FocusDurationMs);
    }

    [Fact]
    public void StorageService_TrimTodayFocus_ClawsBackFirstBloodIfBelowThreshold()
    {
        var storage = new StorageService(_testDir);
        storage.Settings.FirstBloodEnabled = true;
        storage.Settings.VaultEnabled = true;
        string todayKey = StorageService.GetStudyDateKey();

        // Record 20m focus before 10 AM local time (exceeds 15m FirstBloodThresholdMs)
        var refTime = new DateTime(2026, 10, 30, 8, 30, 0, DateTimeKind.Local);
        storage.RecordSession(1_200_000, 300_000, 0, 5.0);
        bool unlocked = storage.TryUnlockFirstBlood(0, todayKey, refTime);
        Assert.True(unlocked);
        Assert.True(storage.Data.DailyStats[todayKey].FirstBloodUnlocked);
        Assert.Equal(3_600_000, storage.Data.VaultBalanceMs);

        // Trim 10 minutes (600,000 ms) -> focus drops to 10m (< 15m FirstBloodThresholdMs)
        storage.TrimTodayFocus(600_000, todayKey);
        Assert.Equal(600_000, storage.GetTodayFocusMs(todayKey));
        Assert.False(storage.Data.DailyStats[todayKey].FirstBloodUnlocked);
        Assert.Equal(0, storage.Data.DailyStats[todayKey].FirstBloodBonusMs);
        Assert.Equal(0, storage.Data.VaultBalanceMs);

        // Verify persistence
        var reloaded = new StorageService(_testDir);
        Assert.False(reloaded.Data.DailyStats[todayKey].FirstBloodUnlocked);
        Assert.Equal(0, reloaded.Data.VaultBalanceMs);
    }

    [Fact]
    public void StorageService_IsFreshInstall_TrueOnlyWhenSettingsFileWasCreated()
    {
        var first = new StorageService(_testDir);
        Assert.True(first.IsFreshInstall);

        var second = new StorageService(_testDir);
        Assert.False(second.IsFreshInstall);
    }

    [Fact]
    public void StorageService_CorruptSettingsWithoutBackup_RecoversToMinimalMode()
    {
        Directory.CreateDirectory(_testDir);
        File.WriteAllText(Path.Combine(_testDir, "settings.json"), "{ invalid json");

        var recovered = new StorageService(_testDir);

        Assert.False(recovered.Settings.VaultEnabled);
        Assert.False(recovered.Settings.DriftTrackingEnabled);
        Assert.False(recovered.Settings.TestArenaEnabled);
        Assert.Equal(AppSettings.CurrentSettingsSchemaVersion, recovered.Settings.SettingsSchemaVersion);
        Assert.False(string.IsNullOrEmpty(recovered.LastRecoveryWarning));
    }
}

