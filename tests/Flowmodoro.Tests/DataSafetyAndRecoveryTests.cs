using System;
using System.IO;
using System.Linq;
using Flowmodoro.Models;
using Flowmodoro.Services;
using Xunit;

namespace Flowmodoro.Tests;

public class DataSafetyAndRecoveryTests : IDisposable
{
    private readonly string _tempDir;

    public DataSafetyAndRecoveryTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"FlowmodoroSafetyTest_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, true); } catch { }
    }

    [Fact]
    public void SaveData_MaintainsRollingBackupFile()
    {
        var storage = new StorageService(_tempDir);
        storage.RecordSession(1_800_000, 0, 0, 5.0, "2026-11-20"); // 30m
        storage.RecordSession(3_600_000, 0, 0, 5.0, "2026-11-21"); // 60m

        string dataPath = Path.Combine(_tempDir, "data.json");
        string bakPath = dataPath + ".bak";

        Assert.True(File.Exists(dataPath));
        Assert.True(File.Exists(bakPath));
        Assert.Contains("2026-11-20", File.ReadAllText(bakPath));
    }

    [Fact]
    public void LoadAll_CorruptPrimary_QuarantinesAndRestoresFromRollingBackup()
    {
        var storage = new StorageService(_tempDir);
        storage.RecordSession(3_600_000, 0, 0, 5.0, "2026-11-20"); // 1h
        storage.AddVaultBalance(600_000); // triggers second write -> rolling .bak now has the 1h session

        // Corrupt primary data.json with truncated garbage
        string dataPath = Path.Combine(_tempDir, "data.json");
        File.WriteAllText(dataPath, "{ \"VaultBalanceMs\": 999, CORRUPT_TRUNCATED");

        // Reload fresh StorageService -> must NOT wipe data
        var recovered = new StorageService(_tempDir);

        Assert.NotNull(recovered.LastRecoveryWarning);
        Assert.Equal(3_600_000, recovered.Data.DailyStats["2026-11-20"].FocusMs);
        Assert.Single(recovered.Data.Sessions);

        // Corrupt bytes must have been quarantined
        var quarantinedFiles = Directory.GetFiles(_tempDir, "data.json.corrupt.*");
        Assert.Single(quarantinedFiles);
        Assert.Contains("CORRUPT_TRUNCATED", File.ReadAllText(quarantinedFiles[0]));

        // Primary data.json should now be repaired for future loads
        var subsequent = new StorageService(_tempDir);
        Assert.Null(subsequent.LastRecoveryWarning);
        Assert.Equal(3_600_000, subsequent.Data.DailyStats["2026-11-20"].FocusMs);
    }

    [Fact]
    public void LoadAll_CorruptPrimaryWithoutBackup_QuarantinesCorruptFile()
    {
        string dataPath = Path.Combine(_tempDir, "data.json");
        File.WriteAllText(dataPath, "<<<NOT_JSON>>>");

        var storage = new StorageService(_tempDir);

        Assert.NotNull(storage.LastRecoveryWarning);
        var quarantinedFiles = Directory.GetFiles(_tempDir, "data.json.corrupt.*");
        Assert.Single(quarantinedFiles);
        Assert.Equal("<<<NOT_JSON>>>", File.ReadAllText(quarantinedFiles[0]));
    }

    [Fact]
    public void LoadAll_MissingPrimaryWithValidBackup_RestoresFromBackup()
    {
        var storage = new StorageService(_tempDir);
        storage.RecordSession(1_800_000, 0, 0, 5.0, "2026-11-21");
        storage.SaveData(); // ensure .bak has the 30m session

        string dataPath = Path.Combine(_tempDir, "data.json");
        File.Delete(dataPath);

        var recovered = new StorageService(_tempDir);
        Assert.NotNull(recovered.LastRecoveryWarning);
        Assert.Equal(1_800_000, recovered.Data.DailyStats["2026-11-21"].FocusMs);
        Assert.True(File.Exists(dataPath));
    }

    [Fact]
    public void TimerEngine_ActiveFocus_WritesCheckpointAndClearsOnSettle()
    {
        var storage = new StorageService(_tempDir);
        storage.Settings.FirstBloodEnabled = false;
        var engine = new TimerEngine(storage);

        // Simulate 2 minutes of focus -> tick writes checkpoint
        engine.SimulateFocusForTesting(120_000);
        var cp = storage.LoadActiveFocusCheckpoint();
        Assert.NotNull(cp);
        Assert.Equal(120_000, cp!.FocusDurationMs);

        // Clean settlement via TakeBreak clears the checkpoint
        engine.TakeBreak();
        Assert.Null(storage.LoadActiveFocusCheckpoint());
    }

    [Fact]
    public void TimerEngine_RecoverInterruptedFocusSession_LogsFocusBanksVaultAndPreventsDoubleCount()
    {
        var storage = new StorageService(_tempDir);
        storage.Settings.FirstBloodEnabled = false;
        storage.Settings.VaultEnabled = true;
        storage.Settings.FocusToBreakRatio = 5.0;

        // Simulate a leftover checkpoint from a power loss 30 minutes into focus
        storage.SaveActiveFocusCheckpoint(new ActiveFocusCheckpoint
        {
            FocusDurationMs = 1_800_000, // 30m
            StartedUtc = DateTime.UtcNow.AddMinutes(-30),
            UpdatedUtc = DateTime.UtcNow,
            StudyDateKey = "2026-11-21",
            Ratio = 5.0
        });

        var engine = new TimerEngine(storage);
        var recovered = engine.RecoverInterruptedFocusSession();

        Assert.NotNull(recovered);
        Assert.Equal(1_800_000, recovered!.FocusDurationMs);
        Assert.Equal(1_800_000, storage.Data.DailyStats["2026-11-21"].FocusMs);
        Assert.Single(storage.Data.Sessions);
        Assert.Equal(360_000, storage.Data.VaultBalanceMs); // 30m / 5 = 6m banked to Vault
        Assert.Null(storage.LoadActiveFocusCheckpoint());

        // Second call must be a no-op (never double-counted)
        Assert.Null(engine.RecoverInterruptedFocusSession());
        Assert.Equal(1_800_000, storage.Data.DailyStats["2026-11-21"].FocusMs);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FocusSettlement_LeftoverCheckpointDoesNotReplayFocusVaultOrExamTime(bool takeBreak)
    {
        var storage = new StorageService(_tempDir);
        storage.Settings.FirstBloodEnabled = false;
        storage.Settings.VaultEnabled = true;
        storage.Settings.TestArenaEnabled = true;
        storage.SaveSettings();
        var exam = new ScheduledTestItem();
        storage.AddScheduledTest(exam);
        storage.Data.ActiveScheduledTestId = exam.Id;
        var engine = new TimerEngine(storage);
        engine.SimulateFocusForTesting(120_000);
        var checkpoint = storage.LoadActiveFocusCheckpoint()!;

        if (takeBreak)
            engine.TakeBreak();
        else
            engine.Reset();

        // Model interruption after the primary data commit and before deleting the checkpoint.
        storage.SaveActiveFocusCheckpoint(checkpoint);
        var reloaded = new StorageService(_tempDir);
        var recoveredEngine = new TimerEngine(reloaded);
        Assert.Null(recoveredEngine.RecoverInterruptedFocusSession());
        Assert.Null(reloaded.LoadActiveFocusCheckpoint());
        Assert.Equal(checkpoint.SessionId, Assert.Single(reloaded.Data.Sessions).Id);
        Assert.Equal(120_000, reloaded.Data.DailyStats[checkpoint.StudyDateKey].FocusMs);
        Assert.Equal(120_000, Assert.Single(reloaded.Data.ScheduledTests).ActualFocusDurationMs);
        Assert.Equal(takeBreak ? 0 : 24_000, reloaded.Data.VaultBalanceMs);
    }

    [Fact]
    public void Recovery_FailedWriteKeepsCheckpointAndCanRetry()
    {
        var storage = new StorageService(_tempDir);
        storage.Settings.FirstBloodEnabled = false;
        storage.Settings.VaultEnabled = true;
        var engine = new TimerEngine(storage);
        engine.SimulateFocusForTesting(120_000);
        var checkpoint = storage.LoadActiveFocusCheckpoint()!;

        string blockedFile = Path.Combine(_tempDir, "data.json.tmp");
        using (File.Open(blockedFile, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.ThrowsAny<IOException>(() => engine.RecoverInterruptedFocusSession());
            Assert.Empty(storage.Data.Sessions);
            Assert.Equal(0, storage.Data.VaultBalanceMs);
            Assert.Equal(checkpoint.SessionId, storage.LoadActiveFocusCheckpoint()?.SessionId);
        }

        Assert.NotNull(engine.RecoverInterruptedFocusSession());
        Assert.Null(storage.LoadActiveFocusCheckpoint());
        Assert.Equal(checkpoint.SessionId, Assert.Single(storage.Data.Sessions).Id);
        Assert.Equal(24_000, storage.Data.VaultBalanceMs);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BreakSettlement_RollsBackLinkedHistoryAndCanRetry(bool expires)
    {
        var storage = new StorageService(_tempDir);
        storage.Settings.FirstBloodEnabled = false;
        storage.Settings.VaultEnabled = true;
        storage.Settings.DriftTrackingEnabled = true;
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 11, 24, 13, 0, 0, TimeSpan.Zero));
        var engine = new TimerEngine(storage, clock);
        int failures = 0;
        engine.NotificationRequested += (title, _) =>
        {
            if (title == "Timer save failed") failures++;
        };
        engine.StartFocus();
        clock.Advance(TimeSpan.FromMinutes(5));
        engine.TakeBreak();
        var session = Assert.Single(storage.Data.Sessions);
        string studyDate = session.StudyDateKey!;
        clock.Advance(TimeSpan.FromSeconds(expires ? 65 : 20));
        Action finish = expires ? engine.ProcessTick : engine.EndBreakEarly;
        long revision = storage.DataRevision;

        using (BlockDataWrite())
        {
            finish();
            finish();
            Assert.Equal(TimerState.Break, engine.CurrentState);
            Assert.Equal(revision, storage.DataRevision);
            Assert.Equal(0, storage.Data.DailyStats[studyDate].BreakMs);
            Assert.Equal(0, session.BreakDurationMs);
            Assert.Equal(0, storage.Data.VaultBalanceMs);
            Assert.Equal(1, failures);
        }

        finish();
        Assert.Equal(expires ? TimerState.Drift : TimerState.Idle, engine.CurrentState);
        Assert.Equal(revision + 1, storage.DataRevision);
        var reloaded = new StorageService(_tempDir);
        long expectedBreakMs = expires ? 60_000 : 20_000;
        Assert.Equal(expectedBreakMs, reloaded.Data.DailyStats[studyDate].BreakMs);
        Assert.Equal(expectedBreakMs, Assert.Single(reloaded.Data.Sessions).BreakDurationMs);
        Assert.Equal(expires ? 0 : 40_000, reloaded.Data.VaultBalanceMs);
    }

    [Fact]
    public void DriftSettlement_FailedWriteKeepsVaultAndDriftAvailableForRetry()
    {
        var storage = new StorageService(_tempDir);
        storage.Settings.FirstBloodEnabled = false;
        storage.Settings.VaultEnabled = true;
        storage.Settings.DriftTrackingEnabled = true;
        storage.AddVaultBalance(60_000);
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 11, 24, 13, 0, 0, TimeSpan.Zero));
        var engine = new TimerEngine(storage, clock);
        engine.StartDrift();
        clock.Advance(TimeSpan.FromMinutes(3));
        long revision = storage.DataRevision;

        using (BlockDataWrite())
        {
            engine.Reset();
            Assert.Equal(TimerState.Drift, engine.CurrentState);
            Assert.Equal(180_000, engine.GetCurrentDriftMs());
            Assert.Equal(60_000, storage.Data.VaultBalanceMs);
            Assert.Empty(storage.Data.Sessions);
            Assert.Empty(storage.Data.DailyStats);
            Assert.Equal(revision, storage.DataRevision);
        }

        engine.Reset();
        engine.Reset();
        Assert.Equal(TimerState.Idle, engine.CurrentState);
        Assert.Equal(revision + 1, storage.DataRevision);
        var reloaded = new StorageService(_tempDir);
        Assert.Equal(0, reloaded.Data.VaultBalanceMs);
        Assert.Equal(120_000, Assert.Single(reloaded.Data.Sessions).DriftDurationMs);
        Assert.Equal(120_000, reloaded.Data.DailyStats["2026-11-24"].DriftMs);
    }

    [Fact]
    public void VaultWithdrawal_FailedWriteKeepsTheBalanceAndCanRetry()
    {
        var storage = new StorageService(_tempDir);
        storage.Settings.VaultEnabled = true;
        storage.AddVaultBalance(60_000);
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 11, 24, 13, 0, 0, TimeSpan.Zero));
        var engine = new TimerEngine(storage, clock);

        using (BlockDataWrite())
        {
            Assert.False(engine.StartOrExtendBreakFromVault());
            Assert.Equal(TimerState.Idle, engine.CurrentState);
            Assert.Equal(60_000, storage.Data.VaultBalanceMs);
        }

        Assert.True(engine.StartOrExtendBreakFromVault());
        Assert.Equal(TimerState.Break, engine.CurrentState);
        Assert.Equal(60_000, engine.GetRemainingBreakMs());
        Assert.Equal(0, new StorageService(_tempDir).Data.VaultBalanceMs);
    }

    private FileStream BlockDataWrite() =>
        File.Open(Path.Combine(_tempDir, "data.json.tmp"), FileMode.Create, FileAccess.ReadWrite, FileShare.None);

}
