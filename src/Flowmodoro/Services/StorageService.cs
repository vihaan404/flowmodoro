using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Flowmodoro.Models;

namespace Flowmodoro.Services;

public class StorageService
{
    private readonly string _dataDir;
    private readonly string _settingsPath;
    private readonly string _dataPath;
    private readonly string _checkpointPath;
    private readonly object _lock = new();

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public AppSettings Settings { get; private set; } = new();
    public AppData Data { get; private set; } = new();
    internal long SettingsRevision { get; private set; }
    internal long DataRevision { get; private set; }
    public string DataDirectory => _dataDir;
    public string? LastRecoveryWarning { get; private set; }
    public bool IsFreshInstall { get; private set; }

    public StorageService(string? customDir = null)
    {
        _dataDir = customDir ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Flowmodoro"
        );
        Directory.CreateDirectory(_dataDir);

        _settingsPath = Path.Combine(_dataDir, "settings.json");
        _dataPath = Path.Combine(_dataDir, "data.json");
        _checkpointPath = Path.Combine(_dataDir, "active_session.json");

        LoadAll();
    }

    public void LoadAll()
    {
        lock (_lock)
        {
            LastRecoveryWarning = null;

            Settings = LoadJsonWithRecovery<AppSettings>(_settingsPath, "settings", out bool saveDefaultSettings, out string? settingsRecoveryWarning);
            IsFreshInstall = saveDefaultSettings;
            bool recoveredCorruptSettings = !string.IsNullOrEmpty(settingsRecoveryWarning);
            if (recoveredCorruptSettings)
            {
                LastRecoveryWarning = settingsRecoveryWarning;
            }
            bool migratedLegacySettings = false;
            if (saveDefaultSettings || (recoveredCorruptSettings && Settings.SettingsSchemaVersion == 0))
            {
                Settings.SettingsSchemaVersion = AppSettings.CurrentSettingsSchemaVersion;
            }
            else if (Settings.SettingsSchemaVersion < AppSettings.CurrentSettingsSchemaVersion)
            {
                // Preserve full power-user setup for pre-v2 settings.json files without overwriting existing preferences.
                Settings.VaultEnabled = true;
                Settings.DriftTrackingEnabled = true;
                Settings.AggressiveDriftAlertEnabled = true;
                Settings.TestArenaEnabled = true;
                Settings.SettingsSchemaVersion = AppSettings.CurrentSettingsSchemaVersion;
                migratedLegacySettings = true;
            }

            if (saveDefaultSettings || migratedLegacySettings || recoveredCorruptSettings)
            {
                SaveSettings();
            }

            DataRevision++;
            Data = LoadJsonWithRecovery<AppData>(_dataPath, "study data", out bool saveDefaultData, out string? dataRecoveryWarning);
            if (!string.IsNullOrEmpty(dataRecoveryWarning))
            {
                LastRecoveryWarning = dataRecoveryWarning;
            }
            if (saveDefaultData)
            {
                SaveData();
            }

            CheckAndPerformTodoRollover();
        }
    }

    private static T LoadJsonWithRecovery<T>(string primaryPath, string label, out bool shouldSaveDefault, out string? recoveryWarning) where T : new()
    {
        shouldSaveDefault = false;
        recoveryWarning = null;
        string backupPath = primaryPath + ".bak";

        if (File.Exists(primaryPath))
        {
            if (TryDeserializeFile<T>(primaryPath, out var loaded, out var primaryError))
            {
                return loaded!;
            }

            // Primary file is corrupt or unreadable -> quarantine it so original bytes are NEVER lost
            string? quarantinePath = QuarantineCorruptFile(primaryPath);
            App.Log($"[StorageService] Primary {label} failed to load ({primaryError}). Quarantined to: {quarantinePath ?? "failed"}");

            if (File.Exists(backupPath) && TryDeserializeFile<T>(backupPath, out var backupLoaded, out _))
            {
                // Restore primary from valid rolling backup
                WriteAtomic(primaryPath, JsonSerializer.Serialize(backupLoaded, JsonOptions), updateBackup: false);
                recoveryWarning = $"Recovered {label} from automatic backup after detecting a corrupted file.";
                App.Log($"[StorageService] Successfully restored {label} from rolling backup: {backupPath}");
                return backupLoaded!;
            }

            App.Log($"[StorageService] Rolling backup unavailable or unreadable for {label}. Initializing fresh state; corrupt file preserved.");
            recoveryWarning = $"Could not read {label} (original preserved as .corrupt backup). Started with clean state.";
            return new T();
        }

        // Primary missing, but rolling backup exists (e.g., interrupted crash between file operations)
        if (File.Exists(backupPath) && TryDeserializeFile<T>(backupPath, out var recovered, out _))
        {
            WriteAtomic(primaryPath, JsonSerializer.Serialize(recovered, JsonOptions), updateBackup: false);
            recoveryWarning = $"Restored missing {label} from automatic backup.";
            App.Log($"[StorageService] Primary {label} missing; restored from rolling backup.");
            return recovered!;
        }

        shouldSaveDefault = true;
        return new T();
    }

    private static bool TryDeserializeFile<T>(string path, out T? result, out string? error)
    {
        result = default;
        error = null;
        try
        {
            string json = File.ReadAllText(path, Encoding.UTF8);
            if (string.IsNullOrWhiteSpace(json))
            {
                error = "File is empty";
                return false;
            }
            var parsed = JsonSerializer.Deserialize<T>(json, JsonOptions);
            if (parsed == null)
            {
                error = "Deserialized to null";
                return false;
            }
            result = parsed;
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private static string? QuarantineCorruptFile(string primaryPath)
    {
        try
        {
            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss_fff");
            string quarantinePath = $"{primaryPath}.corrupt.{stamp}";
            File.Copy(primaryPath, quarantinePath, overwrite: true);
            return quarantinePath;
        }
        catch (Exception ex)
        {
            App.Log($"[StorageService] Failed to quarantine corrupt file {primaryPath}: {ex.Message}");
            return null;
        }
    }

    public void SaveActiveFocusCheckpoint(ActiveFocusCheckpoint checkpoint)
    {
        lock (_lock)
        {
            try
            {
                WriteAtomic(_checkpointPath, JsonSerializer.Serialize(checkpoint, JsonOptions), updateBackup: false);
            }
            catch (Exception ex)
            {
                App.Log($"[StorageService] Failed to save active focus checkpoint: {ex.Message}");
            }
        }
    }

    public ActiveFocusCheckpoint? LoadActiveFocusCheckpoint()
    {
        lock (_lock)
        {
            if (!File.Exists(_checkpointPath)) return null;
            return TryDeserializeFile<ActiveFocusCheckpoint>(_checkpointPath, out var cp, out _) ? cp : null;
        }
    }

    public void ClearActiveFocusCheckpoint()
    {
        lock (_lock)
        {
            try
            {
                if (File.Exists(_checkpointPath))
                {
                    File.Delete(_checkpointPath);
                }
            }
            catch (Exception ex)
            {
                App.Log($"[StorageService] Failed to clear active focus checkpoint: {ex.Message}");
            }
        }
    }

    public void SaveSettings()
    {
        lock (_lock)
        {
            WriteAtomic(_settingsPath, JsonSerializer.Serialize(Settings, JsonOptions));
            SettingsRevision++;
        }
    }

    public void SaveData()
    {
        lock (_lock)
        {
            WriteAtomic(_dataPath, JsonSerializer.Serialize(Data, JsonOptions));
            DataRevision++;
        }
    }

    public const int DefaultRolloverHour = 4; // 4:00 AM local time rollover for late-night study protection
    public const int FirstBloodCutoffHour = 10; // 10:00 AM local time deadline for the +1h First Blood Vault bonus
    public const long FirstBloodThresholdMs = 15 * 60 * 1000; // 15 minutes
    public const long FirstBloodBonusVaultMs = 60 * 60 * 1000; // +1 hour (60m) Vault bonus when unlocked before 10:00 AM

    public static bool IsBeforeFirstBloodCutoff(DateTime? time = null, int rolloverHour = DefaultRolloverHour)
    {
        DateTime local = time switch
        {
            null => DateTime.Now,
            DateTime { Kind: DateTimeKind.Utc } dt => dt.ToLocalTime(),
            DateTime dt => dt
        };
        return local.Hour >= rolloverHour && local.Hour < FirstBloodCutoffHour;
    }

    public static DateTime GetStudyDate(DateTime? time = null, int rolloverHour = DefaultRolloverHour)
    {
        DateTime local = time switch
        {
            null => DateTime.Now,
            DateTime { Kind: DateTimeKind.Utc } dt => dt.ToLocalTime(),
            DateTime dt => dt
        };
        return local.AddHours(-rolloverHour).Date;
    }

    public static string GetStudyDateKey(DateTime? time = null, int rolloverHour = DefaultRolloverHour)
    {
        return GetStudyDate(time, rolloverHour).ToString("yyyy-MM-dd");
    }

    public static DateTime GetTomorrowStudyDate(DateTime? time = null, int rolloverHour = DefaultRolloverHour)
    {
        return GetStudyDate(time, rolloverHour).AddDays(1);
    }

    public static string GetTomorrowStudyDateKey(DateTime? time = null, int rolloverHour = DefaultRolloverHour)
    {
        return GetTomorrowStudyDate(time, rolloverHour).ToString("yyyy-MM-dd");
    }

    internal static string GetSessionStudyDateKey(SessionRecord session) =>
        string.IsNullOrEmpty(session.StudyDateKey) ? GetStudyDateKey(session.Timestamp) : session.StudyDateKey;

    internal (bool Saved, long? FirstBloodBonus) CommitFocusSession(ActiveFocusCheckpoint focus, bool recordSession,
        long vaultCreditMs, DateTime localNow)
    {
        ScheduledTestItem? exam;
        long? firstBloodBonus = null;
        lock (_lock)
        {
            if (recordSession && Data.Sessions.Exists(session => session.Id == focus.SessionId))
                return (false, null);

            exam = Data.ScheduledTests.Find(test => test.Id == focus.ActiveScheduledTestId);
            long previousExamDuration = exam?.ActualFocusDurationMs ?? 0;
            if (!recordSession && (exam == null || focus.FocusDurationMs <= 0))
                return (false, null);

            Data.DailyStats.TryGetValue(focus.StudyDateKey, out var previousDaily);
            long previousVaultBalance = Data.VaultBalanceMs;
            string previousUnlockDate = Data.LastFirstBloodUnlockDate;

            if (recordSession)
            {
                Data.Sessions.Add(new SessionRecord
                {
                    Id = focus.SessionId,
                    StudyDateKey = focus.StudyDateKey,
                    Timestamp = focus.UpdatedUtc,
                    FocusDurationMs = focus.FocusDurationMs,
                    Ratio = focus.Ratio
                });
                var daily = previousDaily?.Copy() ?? new DailyStats { Date = focus.StudyDateKey };
                daily.FocusMs += focus.FocusDurationMs;
                daily.FirstFocusStartLocal ??= focus.StartedUtc.ToLocalTime().ToString("HH:mm");
                Data.DailyStats[focus.StudyDateKey] = daily;
                Data.VaultBalanceMs += vaultCreditMs;

                if (Settings.FirstBloodEnabled && focus.StudyDateKey == GetStudyDateKey(localNow)
                    && ApplyFirstBloodUnlock(daily, focus.StudyDateKey, 0, localNow))
                {
                    firstBloodBonus = daily.FirstBloodBonusMs;
                }
            }

            if (exam != null)
                exam.ActualFocusDurationMs += focus.FocusDurationMs;

            try
            {
                SaveData();
            }
            catch
            {
                if (recordSession)
                {
                    Data.Sessions.RemoveAt(Data.Sessions.Count - 1);
                    RestoreDailyStats(focus.StudyDateKey, previousDaily);
                    Data.VaultBalanceMs = previousVaultBalance;
                    Data.LastFirstBloodUnlockDate = previousUnlockDate;
                }
                if (exam != null)
                    exam.ActualFocusDurationMs = previousExamDuration;
                throw;
            }
        }

        if (exam != null)
            ScheduledTestsChanged?.Invoke();
        return (true, firstBloodBonus);
    }

    private void RestoreDailyStats(string studyDateKey, DailyStats? previousDaily)
    {
        if (previousDaily == null)
            Data.DailyStats.Remove(studyDateKey);
        else
            Data.DailyStats[studyDateKey] = previousDaily;
    }

    public SessionRecord RecordSession(long focusMs, long breakMs, long driftMs, double ratio, string? overrideDateKey = null)
    {
        lock (_lock)
        {
            var session = new SessionRecord
            {
                FocusDurationMs = focusMs,
                BreakDurationMs = breakMs,
                DriftDurationMs = driftMs,
                Ratio = ratio,
                StudyDateKey = overrideDateKey,
                Timestamp = DateTime.UtcNow
            };
            Data.Sessions.Add(session);

            string todayKey = overrideDateKey ?? GetStudyDateKey();
            if (!Data.DailyStats.TryGetValue(todayKey, out var daily))
            {
                daily = new DailyStats { Date = todayKey };
                Data.DailyStats[todayKey] = daily;
            }

            daily.FocusMs += focusMs;
            daily.BreakMs += breakMs;
            daily.DriftMs += driftMs;

            if (focusMs > 0 && string.IsNullOrEmpty(daily.FirstFocusStartLocal))
            {
                daily.FirstFocusStartLocal = DateTime.Now.AddMilliseconds(-focusMs).ToString("HH:mm");
            }

            SaveData();
            return session;
        }
    }

    public void RecordFocusStart(DateTime? localStartTime = null, string? overrideDateKey = null)
    {
        lock (_lock)
        {
            DateTime nowLocal = localStartTime ?? DateTime.Now;
            string todayKey = overrideDateKey ?? GetStudyDateKey(nowLocal);
            if (!Data.DailyStats.TryGetValue(todayKey, out var daily))
            {
                daily = new DailyStats { Date = todayKey };
                Data.DailyStats[todayKey] = daily;
            }

            if (string.IsNullOrEmpty(daily.FirstFocusStartLocal))
            {
                daily.FirstFocusStartLocal = nowLocal.ToString("HH:mm");
                SaveData();
            }
        }
    }

    internal void CommitBreakSettlement(long consumedMs, long vaultCreditMs, Guid? sessionId, string studyDateKey)
    {
        if (consumedMs <= 0 && vaultCreditMs <= 0) return;

        lock (_lock)
        {
            Data.DailyStats.TryGetValue(studyDateKey, out var previousDaily);
            var session = consumedMs > 0 && sessionId.HasValue
                ? Data.Sessions.LastOrDefault(item => item.Id == sessionId.Value)
                : null;
            long previousBreakMs = session?.BreakDurationMs ?? 0;
            long previousVaultMs = Data.VaultBalanceMs;

            if (consumedMs > 0)
            {
                var daily = previousDaily?.Copy() ?? new DailyStats { Date = studyDateKey };
                daily.BreakMs += consumedMs;
                Data.DailyStats[studyDateKey] = daily;
                if (session != null)
                    session.BreakDurationMs += consumedMs;
            }

            Data.VaultBalanceMs += vaultCreditMs;
            try
            {
                SaveData();
            }
            catch
            {
                RestoreDailyStats(studyDateKey, previousDaily);
                if (session != null)
                    session.BreakDurationMs = previousBreakMs;
                Data.VaultBalanceMs = previousVaultMs;
                throw;
            }
        }
    }

    public long GetTodayFocusMs(string? overrideDateKey = null)
    {
        lock (_lock)
        {
            string todayKey = overrideDateKey ?? GetStudyDateKey();
            return Data.DailyStats.TryGetValue(todayKey, out var daily) ? daily.FocusMs : 0;
        }
    }

    public bool TrimTodayFocus(long deductMs, string? overrideDateKey = null)
    {
        if (deductMs <= 0) return false;

        lock (_lock)
        {
            string todayKey = overrideDateKey ?? GetStudyDateKey();
            if (Data.DailyStats.TryGetValue(todayKey, out var daily))
            {
                daily.FocusMs = Math.Max(0, daily.FocusMs - deductMs);
                if (daily.FocusMs < FirstBloodThresholdMs)
                {
                    if (daily.FirstBloodBonusMs > 0)
                    {
                        Data.VaultBalanceMs = Math.Max(0, Data.VaultBalanceMs - daily.FirstBloodBonusMs);
                        daily.FirstBloodBonusMs = 0;
                    }
                    daily.FirstBloodUnlocked = false;
                    daily.FirstBloodUnlockedAtLocal = null;
                    if (Data.LastFirstBloodUnlockDate == todayKey)
                    {
                        Data.LastFirstBloodUnlockDate = string.Empty;
                    }
                }
            }

            long remainingToDeduct = deductMs;
            for (int i = Data.Sessions.Count - 1; i >= 0 && remainingToDeduct > 0; i--)
            {
                var s = Data.Sessions[i];
                if (GetSessionStudyDateKey(s) == todayKey && s.FocusDurationMs > 0)
                {
                    if (s.FocusDurationMs <= remainingToDeduct)
                    {
                        remainingToDeduct -= s.FocusDurationMs;
                        Data.Sessions.RemoveAt(i);
                    }
                    else
                    {
                        s.FocusDurationMs -= remainingToDeduct;
                        remainingToDeduct = 0;
                    }
                }
            }

            SaveData();
            return true;
        }
    }

    public bool IsFirstBloodUnlocked(string? overrideDateKey = null)
    {
        lock (_lock)
        {
            string todayKey = overrideDateKey ?? GetStudyDateKey();
            if (Data.LastFirstBloodUnlockDate == todayKey)
            {
                return true;
            }
            if (Data.DailyStats.TryGetValue(todayKey, out var daily))
            {
                return daily.FirstBloodUnlocked || daily.FocusMs >= FirstBloodThresholdMs;
            }
            return false;
        }
    }

    public bool TryUnlockFirstBlood(long inProgressFocusMs = 0, string? overrideDateKey = null, DateTime? referenceLocalTime = null)
    {
        lock (_lock)
        {
            DateTime nowLocal = referenceLocalTime switch
            {
                null => DateTime.Now,
                DateTime { Kind: DateTimeKind.Utc } dt => dt.ToLocalTime(),
                DateTime dt => dt
            };

            string todayKey = overrideDateKey ?? GetStudyDateKey(nowLocal);
            if (!Data.DailyStats.TryGetValue(todayKey, out var daily))
            {
                daily = new DailyStats { Date = todayKey };
                Data.DailyStats[todayKey] = daily;
            }

            if (!ApplyFirstBloodUnlock(daily, todayKey, inProgressFocusMs, nowLocal))
                return false;

            SaveData();
            return true;
        }
    }

    private bool ApplyFirstBloodUnlock(DailyStats daily, string studyDateKey, long inProgressFocusMs, DateTime nowLocal)
    {
        if (daily.FirstBloodUnlocked || Data.LastFirstBloodUnlockDate == studyDateKey)
        {
            daily.FirstBloodUnlocked = true;
            return false;
        }

        if (daily.FocusMs + Math.Max(0, inProgressFocusMs) < FirstBloodThresholdMs)
            return false;

        daily.FirstBloodUnlocked = true;
        daily.FirstBloodUnlockedAtLocal = nowLocal.ToString("HH:mm");
        Data.LastFirstBloodUnlockDate = studyDateKey;
        daily.FirstBloodBonusMs = (Settings.VaultEnabled && IsBeforeFirstBloodCutoff(nowLocal)) ? FirstBloodBonusVaultMs : 0;
        Data.VaultBalanceMs += daily.FirstBloodBonusMs;
        return true;
    }

    public void AddVaultBalance(long amountMs)
    {
        lock (_lock)
        {
            Data.VaultBalanceMs += Math.Max(0, amountMs);
            SaveData();
        }
    }

    public bool TryWithdrawVault(long amountMs, out long actualWithdrawn)
    {
        lock (_lock)
        {
            if (Data.VaultBalanceMs <= 0 || amountMs <= 0)
            {
                actualWithdrawn = 0;
                return false;
            }

            actualWithdrawn = Math.Min(Data.VaultBalanceMs, amountMs);
            Data.VaultBalanceMs -= actualWithdrawn;
            try
            {
                SaveData();
            }
            catch
            {
                Data.VaultBalanceMs += actualWithdrawn;
                throw;
            }
            return true;
        }
    }

    internal (long AbsorbedMs, long LoggedMs) CommitDriftSettlement(
        long driftMs, double ratio, string studyDateKey, DateTime utcNow, bool absorbFromVault = true)
    {
        if (driftMs <= 0) return (0, 0);

        lock (_lock)
        {
            long previousVaultMs = Data.VaultBalanceMs;
            long absorbedMs = absorbFromVault ? Math.Min(Math.Max(0, previousVaultMs), driftMs) : 0;
            long loggedMs = driftMs - absorbedMs;
            Data.DailyStats.TryGetValue(studyDateKey, out var previousDaily);

            Data.VaultBalanceMs -= absorbedMs;
            if (loggedMs > 0)
            {
                var daily = previousDaily?.Copy() ?? new DailyStats { Date = studyDateKey };
                daily.DriftMs += loggedMs;
                Data.DailyStats[studyDateKey] = daily;
                Data.Sessions.Add(new SessionRecord
                {
                    StudyDateKey = studyDateKey,
                    Timestamp = utcNow,
                    DriftDurationMs = loggedMs,
                    Ratio = ratio
                });
            }

            try
            {
                SaveData();
            }
            catch
            {
                if (loggedMs > 0)
                {
                    RestoreDailyStats(studyDateKey, previousDaily);
                    Data.Sessions.RemoveAt(Data.Sessions.Count - 1);
                }
                Data.VaultBalanceMs = previousVaultMs;
                throw;
            }

            return (absorbedMs, loggedMs);
        }
    }

    public void ResetTodayDrift(string? overrideDateKey = null)
    {
        lock (_lock)
        {
            string todayKey = overrideDateKey ?? GetStudyDateKey();
            if (Data.DailyStats.TryGetValue(todayKey, out var daily))
            {
                daily.DriftMs = 0;
            }

            foreach (var s in Data.Sessions)
            {
                if (GetSessionStudyDateKey(s) == todayKey && s.DriftDurationMs > 0)
                {
                    s.DriftDurationMs = 0;
                }
            }

            SaveData();
        }
    }

    // --- TODO & HABIT MANAGEMENT ---

    public void CheckAndPerformTodoRollover(string? overrideDateKey = null, DateTime? utcNow = null)
    {
        lock (_lock)
        {
            string todayKey = overrideDateKey ?? GetStudyDateKey();

            if (Data.LastTodoRolloverDate != todayKey)
            {
                // 1. Zero-Rollover Protocol: Expire and prune all prior days' tasks (strictly < todayKey).
                // Incomplete tasks from yesterday do NOT roll over; today begins with a clean slate.
                // Pre-planned future tasks (e.g. tomorrow's battle roll) are preserved!
                Data.Todos.RemoveAll(t => string.CompareOrdinal(t.DateKey, todayKey) < 0);

                // 3. Normalize Order (0..N-1) for existing & rolled-over tasks on todayKey
                var existingTodayTasks = Data.Todos
                    .Where(t => t.DateKey == todayKey)
                    .OrderBy(t => t.Order)
                    .ThenBy(t => t.CreatedAt)
                    .ToList();

                for (int i = 0; i < existingTodayTasks.Count; i++)
                {
                    existingTodayTasks[i].Order = i;
                }

                // 4. Populate active recurring habits for today if not already present
                foreach (var template in Data.RecurringTodos.Where(r => r.IsActive).OrderBy(r => r.Order))
                {
                    bool existsToday = Data.Todos.Any(t =>
                        t.DateKey == todayKey &&
                        t.RecurringTemplateId == template.Id);

                    if (!existsToday)
                    {
                        int nextOrder = Data.Todos.Where(t => t.DateKey == todayKey).Select(t => t.Order).DefaultIfEmpty(-1).Max() + 1;
                        Data.Todos.Add(new TodoItem
                        {
                            Text = template.Text,
                            IsCompleted = false,
                            DateKey = todayKey,
                            RecurringTemplateId = template.Id,
                            Order = nextOrder
                        });
                    }
                }

                // 5. Zero-Debt Test Protocol: Auto-drop prior days' unattempted tests as Missed
                bool testsChanged = false;
                foreach (var test in Data.ScheduledTests)
                {
                    string testDateKey = GetStudyDateKey(test.ScheduledTime);
                    if (string.CompareOrdinal(testDateKey, todayKey) < 0)
                    {
                        if (test.State == TestState.Scheduled || test.State == TestState.PreFlight)
                        {
                            if (test.IsLockedIn)
                            {
                                test.State = TestState.Forfeited;
                                test.Score = "What a Pixie";
                            }
                            else
                            {
                                test.State = TestState.Missed;
                                test.Score ??= "Missed (Unattempted)";
                            }
                            test.CompletedAt = utcNow ?? DateTime.UtcNow;
                            testsChanged = true;
                        }
                    }
                }

                if (!string.IsNullOrEmpty(Data.ActiveScheduledTestId))
                {
                    var active = Data.ScheduledTests.FirstOrDefault(t => t.Id == Data.ActiveScheduledTestId);
                    if (active == null || active.State == TestState.Missed || active.State == TestState.Completed)
                    {
                        Data.ActiveScheduledTestId = null;
                        testsChanged = true;
                    }
                }

                bool clearMeltdown = Data.IsReactorMeltdownActive || Data.MeltdownGraceExpiryUtc.HasValue;
                Data.IsReactorMeltdownActive = false;
                Data.MeltdownGraceExpiryUtc = null;
                Data.LastTodoRolloverDate = todayKey;
                SaveData();

                if (clearMeltdown)
                    MeltdownChanged?.Invoke();

                if (testsChanged)
                {
                    ScheduledTestsChanged?.Invoke();
                }
            }
        }
    }

    public List<TodoItem> GetTodayTodos(string? overrideDateKey = null)
    {
        lock (_lock)
        {
            string targetKey = overrideDateKey ?? GetStudyDateKey();
            CheckAndPerformTodoRollover(targetKey);
            return Data.Todos
                .Where(t => t.DateKey == targetKey)
                .OrderBy(t => t.Order)
                .ThenBy(t => t.CreatedAt)
                .ToList();
        }
    }

    public List<TodoItem> GetTomorrowTodos()
    {
        lock (_lock)
        {
            string currentKey = GetStudyDateKey();
            CheckAndPerformTodoRollover(currentKey);
            string tomorrowKey = GetTomorrowStudyDateKey();
            return Data.Todos
                .Where(t => t.DateKey == tomorrowKey)
                .OrderBy(t => t.Order)
                .ThenBy(t => t.CreatedAt)
                .ToList();
        }
    }

    public event Action? TodosChanged;

    public TodoItem AddTodo(string text, string? recurringTemplateId = null, string? overrideDateKey = null)
    {
        TodoItem item;
        lock (_lock)
        {
            if (overrideDateKey == null)
            {
                CheckAndPerformTodoRollover(GetStudyDateKey());
            }
            string targetKey = overrideDateKey ?? GetStudyDateKey();

            int nextOrder = Data.Todos.Where(t => t.DateKey == targetKey).Select(t => t.Order).DefaultIfEmpty(-1).Max() + 1;
            item = new TodoItem
            {
                Text = text.Trim(),
                IsCompleted = false,
                DateKey = targetKey,
                Order = nextOrder,
                RecurringTemplateId = recurringTemplateId
            };
            Data.Todos.Add(item);
            SaveData();
        }
        TodosChanged?.Invoke();
        return item;
    }

    public bool ToggleTodo(string id)
    {
        bool result = false;
        bool changed = false;
        lock (_lock)
        {
            var item = Data.Todos.FirstOrDefault(t => t.Id == id);
            if (item != null)
            {
                item.IsCompleted = !item.IsCompleted;
                SaveData();
                result = item.IsCompleted;
                changed = true;
            }
        }
        if (changed) TodosChanged?.Invoke();
        return result;
    }

    public void UpdateTodoText(string id, string newText)
    {
        bool changed = false;
        lock (_lock)
        {
            string trimmed = newText.Trim();
            if (string.IsNullOrEmpty(trimmed)) return;

            var item = Data.Todos.FirstOrDefault(t => t.Id == id);
            if (item != null && item.Text != trimmed)
            {
                item.Text = trimmed;
                SaveData();
                changed = true;
            }
        }
        if (changed) TodosChanged?.Invoke();
    }

    public bool DeleteTodo(string id)
    {
        bool changed = false;
        lock (_lock)
        {
            int removed = Data.Todos.RemoveAll(t => t.Id == id);
            if (removed > 0)
            {
                SaveData();
                changed = true;
            }
        }
        if (changed) TodosChanged?.Invoke();
        return changed;
    }

    public void ReorderTodos(List<string> orderedIds, string? overrideDateKey = null)
    {
        lock (_lock)
        {
            string todayKey = overrideDateKey ?? GetStudyDateKey();
            for (int i = 0; i < orderedIds.Count; i++)
            {
                string id = orderedIds[i];
                var item = Data.Todos.FirstOrDefault(t => t.Id == id && t.DateKey == todayKey);
                if (item != null)
                {
                    item.Order = i;
                }
            }
            SaveData();
        }
        TodosChanged?.Invoke();
    }

    public bool PinTodoToTop(string id, string? overrideDateKey = null)
    {
        bool changed = false;
        lock (_lock)
        {
            string todayKey = overrideDateKey ?? GetStudyDateKey();
            var todayTodos = Data.Todos
                .Where(t => t.DateKey == todayKey)
                .OrderBy(t => t.Order)
                .ThenBy(t => t.CreatedAt)
                .ToList();

            var target = todayTodos.FirstOrDefault(t => t.Id == id);
            if (target != null)
            {
                target.IsCompleted = false;
                todayTodos.Remove(target);
                todayTodos.Insert(0, target);
                for (int i = 0; i < todayTodos.Count; i++)
                {
                    todayTodos[i].Order = i;
                }
                SaveData();
                changed = true;
            }
        }
        if (changed) TodosChanged?.Invoke();
        return changed;
    }

    public List<RecurringTodoTemplate> GetRecurringTemplates()
    {
        lock (_lock)
        {
            return Data.RecurringTodos.OrderBy(r => r.Order).ToList();
        }
    }

    public RecurringTodoTemplate AddRecurringTemplate(string text)
    {
        RecurringTodoTemplate template;
        lock (_lock)
        {
            int nextOrder = Data.RecurringTodos.Select(r => r.Order).DefaultIfEmpty(-1).Max() + 1;
            template = new RecurringTodoTemplate
            {
                Text = text.Trim(),
                IsActive = true,
                Order = nextOrder
            };
            Data.RecurringTodos.Add(template);

            // Also instantiate for today if not already present
            string todayKey = GetStudyDateKey();
            bool existsToday = Data.Todos.Any(t =>
                t.DateKey == todayKey &&
                t.RecurringTemplateId == template.Id);

            if (!existsToday)
            {
                int nextTodoOrder = Data.Todos.Where(t => t.DateKey == todayKey).Select(t => t.Order).DefaultIfEmpty(-1).Max() + 1;
                Data.Todos.Add(new TodoItem
                {
                    Text = template.Text,
                    IsCompleted = false,
                    DateKey = todayKey,
                    RecurringTemplateId = template.Id,
                    Order = nextTodoOrder
                });
            }

            SaveData();
        }
        TodosChanged?.Invoke();
        return template;
    }

    public void UpdateRecurringTemplateText(string id, string newText)
    {
        bool changed = false;
        lock (_lock)
        {
            string trimmed = newText.Trim();
            if (string.IsNullOrEmpty(trimmed)) return;

            var template = Data.RecurringTodos.FirstOrDefault(r => r.Id == id);
            if (template != null && template.Text != trimmed)
            {
                template.Text = trimmed;
                string todayKey = GetStudyDateKey();
                foreach (var todo in Data.Todos.Where(t => t.DateKey == todayKey && t.RecurringTemplateId == id))
                {
                    todo.Text = trimmed;
                }
                SaveData();
                changed = true;
            }
        }
        if (changed) TodosChanged?.Invoke();
    }

    public bool DeleteRecurringTemplate(string id)
    {
        bool changed = false;
        lock (_lock)
        {
            int removed = Data.RecurringTodos.RemoveAll(r => r.Id == id);
            if (removed > 0)
            {
                string todayKey = GetStudyDateKey();
                Data.Todos.RemoveAll(t => t.DateKey == todayKey && t.RecurringTemplateId == id && !t.IsCompleted);
                SaveData();
                changed = true;
            }
        }
        if (changed) TodosChanged?.Invoke();
        return changed;
    }

    public bool ToggleRecurringTemplate(string id)
    {
        bool result = false;
        bool changed = false;
        lock (_lock)
        {
            var template = Data.RecurringTodos.FirstOrDefault(r => r.Id == id);
            if (template != null)
            {
                template.IsActive = !template.IsActive;
                result = template.IsActive;
                changed = true;
                string todayKey = GetStudyDateKey();

                if (template.IsActive)
                {
                    bool existsToday = Data.Todos.Any(t =>
                        t.DateKey == todayKey &&
                        t.RecurringTemplateId == template.Id);

                    if (!existsToday)
                    {
                        int nextTodoOrder = Data.Todos.Where(t => t.DateKey == todayKey).Select(t => t.Order).DefaultIfEmpty(-1).Max() + 1;
                        Data.Todos.Add(new TodoItem
                        {
                            Text = template.Text,
                            IsCompleted = false,
                            DateKey = todayKey,
                            RecurringTemplateId = template.Id,
                            Order = nextTodoOrder
                        });
                    }
                }
                else
                {
                    Data.Todos.RemoveAll(t => t.DateKey == todayKey && t.RecurringTemplateId == template.Id && !t.IsCompleted);
                }

                SaveData();
            }
        }
        if (changed) TodosChanged?.Invoke();
        return result;
    }

    // --- TEST ARENA & MELTDOWN PROTOCOL ---

    public event Action? ScheduledTestsChanged;
    public event Action? MeltdownChanged;

    public List<ScheduledTestItem> GetScheduledTests()
    {
        lock (_lock)
        {
            return Data.ScheduledTests.OrderBy(t => t.ScheduledTime).ToList();
        }
    }

    public List<ScheduledTestItem> GetPendingScheduledTests()
    {
        lock (_lock)
        {
            var pending = new List<ScheduledTestItem>();
            foreach (var t in Data.ScheduledTests)
            {
                if ((t.State == TestState.Scheduled || t.State == TestState.PreFlight) && (!t.PreFlightLaunched || !t.TestLaunched))
                {
                    pending.Add(t);
                }
            }
            return pending;
        }
    }

    public void AddScheduledTest(ScheduledTestItem test)
    {
        lock (_lock)
        {
            Data.ScheduledTests.Add(test);
            SaveData();
        }
        ScheduledTestsChanged?.Invoke();
    }

    public void AddScheduledTests(IEnumerable<ScheduledTestItem> tests)
    {
        lock (_lock)
        {
            Data.ScheduledTests.AddRange(tests);
            SaveData();
        }
        ScheduledTestsChanged?.Invoke();
    }

    public void UpdateScheduledTest(ScheduledTestItem test)
    {
        lock (_lock)
        {
            int index = Data.ScheduledTests.FindIndex(t => t.Id == test.Id);
            if (index >= 0)
            {
                Data.ScheduledTests[index] = test;
                SaveData();
            }
        }
        ScheduledTestsChanged?.Invoke();
    }

    public bool DeleteScheduledTest(string id)
    {
        bool removed = false;
        lock (_lock)
        {
            removed = Data.ScheduledTests.RemoveAll(t => t.Id == id) > 0;
            if (removed)
            {
                if (Data.ActiveScheduledTestId == id)
                {
                    Data.ActiveScheduledTestId = null;
                }
                SaveData();
            }
        }
        if (removed) ScheduledTestsChanged?.Invoke();
        return removed;
    }

    public void SetMeltdownState(bool active, DateTime? graceExpiry = null)
    {
        lock (_lock)
        {
            Data.IsReactorMeltdownActive = active;
            Data.MeltdownGraceExpiryUtc = graceExpiry;
            SaveData();
        }
        MeltdownChanged?.Invoke();
    }

    private static void WriteAtomic(string filePath, string content, bool updateBackup = true)
    {
        string tempFile = filePath + ".tmp";
        string backupFile = filePath + ".bak";
        byte[] bytes = Encoding.UTF8.GetBytes(content);

        using (var fs = new FileStream(tempFile, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
        {
            fs.Write(bytes, 0, bytes.Length);
            fs.Flush(flushToDisk: true);
        }

        if (updateBackup && File.Exists(filePath))
        {
            try
            {
                File.Replace(tempFile, filePath, backupFile, ignoreMetadataErrors: true);
                return;
            }
            catch
            {
                // Fallback if File.Replace is unsupported on a volume
                try { File.Copy(filePath, backupFile, overwrite: true); } catch { }
            }
        }

        File.Move(tempFile, filePath, overwrite: true);
    }
}
