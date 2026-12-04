using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Threading;
using Flowmodoro.Models;

namespace Flowmodoro.Services;

public class TimerEngine
{
    private readonly StorageService _storage;
    private readonly DispatcherTimer _timer;
    private readonly DispatcherTimer _schedulerTimer;

    private readonly TimeProvider _clock;
    private readonly SessionTimer _sessionTimer;
    private readonly ExamScheduler _examScheduler;
    private string _activeStudyDateKey;

    public TimerState CurrentState => _sessionTimer.State;
    private DateTime UtcNow => _clock.GetUtcNow().UtcDateTime;
    private DateTime LocalNow => _clock.GetLocalNow().DateTime;

    public const long MinFocusToSaveMs = 60_000; // 60s minimum focus to save on Stop/Reset/Exit
    public const long CheckpointIntervalMs = 30_000; // 30s crash-recovery checkpoint interval during Focus
    public const long MicroCommitmentDurationMs = 5 * 60 * 1000; // 5m micro-commitment inertia bar
    public const long FirstBloodHostageThresholdMs = 10 * 60 * 1000; // 10m unstarted morning threshold before Center-Screen Hostage triggers

    private DateTime _focusSessionStartedUtc;
    private Guid _focusSessionId;
    private long? _lastCheckpointAt;
    private string _focusStudyDateKey = string.Empty;
    private Guid? _activeSessionId;
    private bool _reportedAccountingSaveFailure;

    public DateTime WakeTimeUtc => _sessionTimer.WakeTimeUtc;

    public event Action? StateChanged;
    public event Action? Tick;
    public event Action? FocusStarted;
    public event Action? BreakStarted;
    public event Action? BreakFinished;
    public event Action? FirstBloodUnlocked;
    public event Action? StudyDayChanged;
    public event Action<string, string>? NotificationRequested;

    public void SendNotification(string title, string message) => NotificationRequested?.Invoke(title, message);

    // Test Arena Events
    public event Action<ScheduledTestItem>? PreFlightTriggered;
    public event Action<ScheduledTestItem>? TestIgnitionTriggered;
    public event Action<ScheduledTestItem>? ExamAttemptStarted;
    public event Action<ScheduledTestItem, long>? TestCompletedPromptRequested;
#pragma warning disable CS0067
    public event Action<ScheduledTestItem, bool>? TestAbandoned;
#pragma warning restore CS0067

    public bool IsFirstBloodUnlocked => !_storage.Settings.FirstBloodEnabled || _storage.IsFirstBloodUnlocked(StorageService.GetStudyDateKey(LocalNow));

    public bool IsHostageModeActive =>
        _storage.Settings.DriftTrackingEnabled &&
        _storage.Settings.AggressiveDriftAlertEnabled && (
            CurrentState == TimerState.Drift ||
            (!IsFirstBloodUnlocked && CurrentState == TimerState.Idle && GetUnstartedDurationMs() >= FirstBloodHostageThresholdMs));

    public void ReconcileModuleSettings()
    {
        if (!_storage.Settings.DriftTrackingEnabled && CurrentState == TimerState.Drift)
        {
            TrySettleOvertime();
            _activeSessionId = null;
            _sessionTimer.EnterIdle();
            if (IsFirstBloodUnlocked) _timer.Stop();
            StateChanged?.Invoke();
            Tick?.Invoke();
            return;
        }

        StateChanged?.Invoke();
    }

    public bool HasValidActiveExam()
    {
        string? activeId = _storage.Data.ActiveScheduledTestId;
        if (string.IsNullOrEmpty(activeId)) return false;

        bool exists = _storage.GetScheduledTests().Exists(t => t.Id == activeId);
        if (!exists)
        {
            _storage.Data.ActiveScheduledTestId = null;
            _storage.SaveData();
            return false;
        }

        return true;
    }

    public double GetHostageScaleMultiplier()
    {
        if (!IsHostageModeActive) return 1.0;

        long ActiveOvertimeMs = CurrentState == TimerState.Drift
            ? GetCurrentDriftMs()
            : Math.Max(0, GetUnstartedDurationMs() - FirstBloodHostageThresholdMs);

        if (ActiveOvertimeMs >= 5 * 60_000) return 1.30;
        if (ActiveOvertimeMs >= 2 * 60_000) return 1.15;
        return 1.0;
    }

    public TimerEngine(StorageService storage) : this(storage, TimeProvider.System) { }

    internal TimerEngine(StorageService storage, TimeProvider clock)
    {
        _storage = storage;
        _clock = clock;
        _sessionTimer = new SessionTimer(clock);
        _activeStudyDateKey = StorageService.GetStudyDateKey(LocalNow);
        _examScheduler = new ExamScheduler(storage);
        _examScheduler.PreFlightDue += test =>
        {
            BrowserLauncher.LaunchPortal(string.IsNullOrWhiteSpace(test.PortalUrl) ? test.TestUrl : test.PortalUrl);
            PreFlightTriggered?.Invoke(test);
        };
        _examScheduler.IgnitionDue += test =>
        {
            BrowserLauncher.LaunchFullscreenTest(test.TestUrl);
            TestIgnitionTriggered?.Invoke(test);
        };
        _timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(500)
        };
        _timer.Tick += OnTimerTick;

        _schedulerTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _schedulerTimer.Tick += OnSchedulerTick;
        _schedulerTimer.Start();

        if (!IsFirstBloodUnlocked)
        {
            _timer.Start();
        }
    }

    public void EnsureTimerRunningIfNeeded()
    {
        if (!_timer.IsEnabled && CurrentState != TimerState.Paused
            && (CurrentState != TimerState.Idle || !IsFirstBloodUnlocked))
        {
            _timer.Start();
        }
    }

    public void EnforceNonNeutralMode()
    {
        if (_storage.Settings.NonNeutralModeEnabled && CurrentState == TimerState.Idle)
        {
            StartDrift();
        }
    }

    public void ResetWakeTime(DateTime? utcTime = null)
    {
        _sessionTimer.ResetWakeTime(utcTime);
        EnsureTimerRunningIfNeeded();
        Tick?.Invoke();
    }

    public long GetUnstartedDurationMs() => _sessionTimer.UnstartedMs;

    public string GetFormattedUnstartedTime()
    {
        TimeSpan ts = TimeSpan.FromMilliseconds(GetUnstartedDurationMs());
        return $"{(int)ts.TotalHours:D2}:{ts.Minutes:D2}:{ts.Seconds:D2}";
    }

    public double GetMicroCommitmentProgress()
    {
        if (CurrentState != TimerState.Focus && CurrentState != TimerState.Paused) return 0.0;
        return Math.Clamp(_sessionTimer.FocusMs / (double)MicroCommitmentDurationMs, 0.0, 1.0);
    }

    public double GetBreakProgress()
    {
        if (CurrentState != TimerState.Break || _sessionTimer.BreakAllocationMs <= 0) return 0.0;
        return Math.Clamp(GetRemainingBreakMs() / (double)_sessionTimer.BreakAllocationMs, 0.0, 1.0);
    }

    public void StartFocus()
    {
        if (CurrentState == TimerState.Paused)
        {
            ResumeFocus();
            return;
        }

        if (!TrySettleCurrentSession(bankRemainingToVault: true))
            return;

        DateTimeOffset startedAt = _clock.GetLocalNow();
        _storage.RecordFocusStart(startedAt.DateTime);
        _focusSessionStartedUtc = startedAt.UtcDateTime;
        _focusSessionId = Guid.NewGuid();
        _lastCheckpointAt = null;
        _focusStudyDateKey = StorageService.GetStudyDateKey(startedAt.DateTime);
        _activeSessionId = null;
        _sessionTimer.StartFocus();

        _timer.Start();
        FocusStarted?.Invoke();
        StateChanged?.Invoke();
        Tick?.Invoke();
    }

    public void PauseFocus()
    {
        if (CurrentState != TimerState.Focus)
            return;

        _sessionTimer.PauseFocus();
        if (_sessionTimer.FocusMs >= MinFocusToSaveMs)
            SaveFocusCheckpoint(UtcNow);
        _timer.Stop();
        StateChanged?.Invoke();
        Tick?.Invoke();
    }

    public void ResumeFocus()
    {
        if (CurrentState != TimerState.Paused)
            return;

        _sessionTimer.ResumeFocus();

        _timer.Start();
        StateChanged?.Invoke();
        Tick?.Invoke();
    }

    public void TogglePauseFocus()
    {
        if (CurrentState == TimerState.Focus)
        {
            PauseFocus();
        }
        else if (CurrentState == TimerState.Paused)
        {
            ResumeFocus();
        }
    }

    public void TakeBreak()
    {
        if (CurrentState is not (TimerState.Focus or TimerState.Paused))
            return;

        long focusDurationMs = _sessionTimer.FocusMs;
        if (CurrentState == TimerState.Paused && focusDurationMs <= 0)
            return;

        double ratio = GetFocusRatio();
        long breakDurationMs = (long)(focusDurationMs / ratio);
        if (breakDurationMs < 1000)
        {
            breakDurationMs = 1000; // at least 1 second so Focus -> Break transition always succeeds
        }

        // Break duration is recorded as it is consumed.
        CommitFocus(focusDurationMs, ratio, recordSession: true, vaultCreditMs: 0);
        _activeSessionId = _focusSessionId;
        _sessionTimer.StartBreak(breakDurationMs);

        _timer.Start();
        BreakStarted?.Invoke();
        StateChanged?.Invoke();
        Tick?.Invoke();
    }

    public void EndBreakEarly()
    {
        if (CurrentState != TimerState.Break)
        {
            Reset();
            return;
        }

        bool bankToVault = _storage.Settings.VaultEnabled;
        if (!TrySettleBreak(bankRemainingToVault: bankToVault, out long bankedMs))
            return;

        if (bankToVault && bankedMs > 0)
            NotificationRequested?.Invoke("Break Banked!", $"+{FormatMinutes(bankedMs)} added to your Vault.");

        if (_storage.Settings.NonNeutralModeEnabled)
        {
            StartFocus();
        }
        else
        {
            Reset();
        }
    }

    public bool WithdrawVault(long requestedMs = 300000) // Default 5 mins
    {
        if (!_storage.Settings.VaultEnabled || CurrentState != TimerState.Break)
            return false;

        if (TryWithdrawBreakTime(requestedMs, out long actualWithdrawnMs))
        {
            _sessionTimer.ExtendBreak(actualWithdrawnMs);
            Tick?.Invoke();
            return true;
        }

        return false;
    }

    public bool StartOrExtendBreakFromVault(long requestedMs = 300000)
    {
        if (!_storage.Settings.VaultEnabled)
            return false;

        if (CurrentState == TimerState.Break)
        {
            return WithdrawVault(requestedMs);
        }

        if (CurrentState != TimerState.Idle && CurrentState != TimerState.Drift)
            return false;

        if (!TrySettleOvertime() || !TryWithdrawBreakTime(requestedMs, out long actualWithdrawnMs))
            return false;

        _activeSessionId = null;
        _sessionTimer.StartBreak(actualWithdrawnMs, withdrawnMs: actualWithdrawnMs);

        _timer.Start();
        BreakStarted?.Invoke();
        StateChanged?.Invoke();
        Tick?.Invoke();
        return true;
    }

    public void StartDrift()
    {
        if (!TrySettleCurrentSession(bankRemainingToVault: false))
            return;
        _activeSessionId = null;
        _sessionTimer.StartDrift();

        _timer.Start();
        StateChanged?.Invoke();
        Tick?.Invoke();
    }

    public void Reset()
    {
        if (_storage.Settings.NonNeutralModeEnabled)
        {
            if (CurrentState == TimerState.Focus || CurrentState == TimerState.Paused)
            {
                TakeBreak();
                return;
            }
            StartDrift();
            return;
        }

        if (!TrySettleCurrentSession(bankRemainingToVault: false))
            return;
        _activeSessionId = null;
        _sessionTimer.EnterIdle();

        if (IsFirstBloodUnlocked)
        {
            _timer.Stop();
        }
        else
        {
            EnsureTimerRunningIfNeeded();
        }
        StateChanged?.Invoke();
        Tick?.Invoke();
    }

    public void HandleSystemSuspend()
    {
        if (!TrySettleCurrentSession(bankRemainingToVault: _storage.Settings.VaultEnabled))
            return;
        _activeSessionId = null;
        _sessionTimer.EnterIdle();

        _timer.Stop();
        StateChanged?.Invoke();
        Tick?.Invoke();
    }

    private bool TrySettleCurrentSession(bool bankRemainingToVault)
    {
        SettleFocusIfNeeded();
        return TrySettleBreak(bankRemainingToVault, out _) && TrySettleOvertime();
    }

    private void SettleFocusIfNeeded()
    {
        if (CurrentState is not (TimerState.Focus or TimerState.Paused))
            return;

        long focusDurationMs = _sessionTimer.FocusMs;
        bool recordSession = focusDurationMs >= MinFocusToSaveMs;
        double ratio = GetFocusRatio();
        long earnedBreakMs = (recordSession && _storage.Settings.VaultEnabled) ? (long)(focusDurationMs / ratio) : 0;

        CommitFocus(focusDurationMs, ratio, recordSession, earnedBreakMs);
        _sessionTimer.EnterIdle();

        if (earnedBreakMs > 0)
        {
            NotificationRequested?.Invoke("Focus Saved & Break Banked!",
                $"{FormatMinutes(focusDurationMs)} focus logged. +{FormatMinutes(earnedBreakMs)} added to Vault.");
        }
        else if (recordSession && !_storage.Settings.VaultEnabled)
        {
            NotificationRequested?.Invoke("Focus Saved!",
                $"{FormatMinutes(focusDurationMs)} of deep focus logged.");
        }
    }

    private void CommitFocus(long focusDurationMs, double ratio, bool recordSession, long vaultCreditMs)
    {
        var focus = CreateFocusCheckpoint(UtcNow, focusDurationMs, ratio);
        var (_, firstBloodBonus) = _storage.CommitFocusSession(focus, recordSession, vaultCreditMs,
            LocalNow);
        _storage.ClearActiveFocusCheckpoint();
        _lastCheckpointAt = null;
        if (firstBloodBonus.HasValue)
            NotifyFirstBloodUnlocked(firstBloodBonus.Value);
    }

    private double GetFocusRatio() =>
        _storage.Settings.FocusToBreakRatio > 0 ? _storage.Settings.FocusToBreakRatio : 5.0;

    private bool TrySettleBreak(bool bankRemainingToVault, out long bankedMs)
    {
        bankedMs = 0;
        if (CurrentState != TimerState.Break) return true;

        long remainingMs = GetRemainingBreakMs();
        long consumedMs = Math.Max(0, _sessionTimer.BreakAllocationMs - remainingMs);
        bankedMs = bankRemainingToVault ? remainingMs : Math.Min(remainingMs, _sessionTimer.BreakWithdrawnMs);
        if (!TryCommitBreak(consumedMs, bankedMs)) return false;

        _sessionTimer.EnterIdle();
        _activeSessionId = null;
        return true;
    }

    private bool TryCommitBreak(long consumedMs, long bankedMs)
    {
        try
        {
            _storage.CommitBreakSettlement(consumedMs, bankedMs, _activeSessionId, StorageService.GetStudyDateKey(LocalNow));
            _reportedAccountingSaveFailure = false;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ReportAccountingSaveFailure(ex);
            return false;
        }
    }

    private bool TryWithdrawBreakTime(long requestedMs, out long withdrawnMs)
    {
        try
        {
            if (!_storage.TryWithdrawVault(requestedMs, out withdrawnMs)) return false;

            _reportedAccountingSaveFailure = false;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            withdrawnMs = 0;
            ReportAccountingSaveFailure(ex);
            return false;
        }
    }

    private void ReportAccountingSaveFailure(Exception ex)
    {
        if (_reportedAccountingSaveFailure) return;

        _reportedAccountingSaveFailure = true;
        App.Log($"[TimerEngine] Could not save break or drift accounting: {ex.Message}");
        NotificationRequested?.Invoke("Timer save failed", "Check disk access and try the timer action again.");
    }

    private void CheckFirstBloodProgress(long inProgressFocusMs)
    {
        if (!_storage.Settings.FirstBloodEnabled) return;

        DateTime refTime = LocalNow;
        string todayKey = StorageService.GetStudyDateKey(refTime);

        if (_focusStudyDateKey == todayKey && _storage.TryUnlockFirstBlood(inProgressFocusMs, todayKey, refTime))
        {
            long bonusMs = _storage.Data.DailyStats[todayKey].FirstBloodBonusMs;
            NotifyFirstBloodUnlocked(bonusMs);
        }
    }

    private void NotifyFirstBloodUnlocked(long bonusMs)
    {
        FirstBloodUnlocked?.Invoke();
        if (bonusMs > 0)
        {
            NotificationRequested?.Invoke("🔥 First Blood Unlocked! (+1h Vault)",
                "15m of focus completed before 10:00 AM! +1h added to your Vault.");
        }
        else
        {
            NotificationRequested?.Invoke("First Blood Completed",
                "First 15m of focus logged today (10:00 AM +1h Vault window passed).");
        }
    }

    private bool TrySettleOvertime()
    {
        if (CurrentState != TimerState.Drift) return true;

        long driftMs = _sessionTimer.DriftMs;
        if (driftMs <= 0) return true;

        long absorbedMs;
        long loggedMs;
        try
        {
            var now = _clock.GetLocalNow();
            (absorbedMs, loggedMs) = _storage.CommitDriftSettlement(driftMs,
                _storage.Settings.FocusToBreakRatio, StorageService.GetStudyDateKey(now.DateTime), now.UtcDateTime,
                absorbFromVault: _storage.Settings.VaultEnabled);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ReportAccountingSaveFailure(ex);
            return false;
        }

        _reportedAccountingSaveFailure = false;
        _sessionTimer.ClearDrift();

        if (absorbedMs > 0 && loggedMs == 0)
        {
            NotificationRequested?.Invoke("Vault Protected You!",
                $"-{FormatMinutes(absorbedMs)} absorbed by Vault. Remaining: {FormatMinutes(_storage.Data.VaultBalanceMs)}");
        }
        else if (absorbedMs > 0)
        {
            NotificationRequested?.Invoke("Vault Emptied",
                $"-{FormatMinutes(absorbedMs)} covered by Vault. {FormatMinutes(loggedMs)} overtime logged.");
        }
        return true;
    }

    internal void SimulateFocusForTesting(long focusMs)
    {
        _focusSessionStartedUtc = UtcNow.AddMilliseconds(-focusMs);
        _focusSessionId = Guid.NewGuid();
        _focusStudyDateKey = StorageService.GetStudyDateKey(LocalNow);
        _lastCheckpointAt = null;
        _sessionTimer.StartFocus(focusMs, running: false);
        StateChanged?.Invoke();
        ProcessTick();
    }

    internal void SimulateBreakForTesting(long totalBreakMs, long remainingBreakMs, Guid? sessionId = null, long withdrawnVaultMs = 0)
    {
        _sessionTimer.StartBreak(totalBreakMs, withdrawnVaultMs, totalBreakMs - remainingBreakMs);
        _activeSessionId = sessionId;
    }

    internal void SimulateDriftForTesting(long driftMs)
    {
        _sessionTimer.StartDrift(driftMs);
        StateChanged?.Invoke();
        ProcessTick();
    }

    internal void ProcessTick()
    {
        OnTimerTick(this, EventArgs.Empty);
    }

    public static string FormatMinutes(long ms)
    {
        TimeSpan ts = TimeSpan.FromMilliseconds(ms);
        if (ts.TotalMinutes < 1) return $"{ts.Seconds}s";
        if (ts.TotalHours >= 1) return $"{(int)ts.TotalHours}h {ts.Minutes}m";
        return ts.Seconds > 0 ? $"{ts.Minutes}m {ts.Seconds}s" : $"{ts.Minutes}m";
    }

    private ActiveFocusCheckpoint CreateFocusCheckpoint(DateTime nowUtc, long focusDurationMs, double ratio) =>
        new()
        {
            SessionId = _focusSessionId,
            FocusDurationMs = focusDurationMs,
            StartedUtc = _focusSessionStartedUtc,
            UpdatedUtc = nowUtc,
            StudyDateKey = _focusStudyDateKey,
            Ratio = ratio,
            ActiveScheduledTestId = _storage.Data.ActiveScheduledTestId
        };

    private void SaveFocusCheckpoint(DateTime nowUtc)
    {
        _storage.SaveActiveFocusCheckpoint(CreateFocusCheckpoint(nowUtc, _sessionTimer.FocusMs, GetFocusRatio()));
        _lastCheckpointAt = _clock.GetTimestamp();
    }

    public ActiveFocusCheckpoint? RecoverInterruptedFocusSession()
    {
        var focus = _storage.LoadActiveFocusCheckpoint();
        if (focus == null) return null;
        if (focus.FocusDurationMs < MinFocusToSaveMs)
        {
            _storage.ClearActiveFocusCheckpoint();
            return null;
        }

        // Legacy checkpoints have no ID. Derive one so retrying the same file is also idempotent.
        if (focus.SessionId == Guid.Empty)
        {
            string identity = FormattableString.Invariant(
                $"{focus.StartedUtc.Ticks}:{focus.UpdatedUtc.Ticks}:{focus.FocusDurationMs}:{focus.ActiveScheduledTestId}");
            focus.SessionId = new Guid(SHA256.HashData(Encoding.UTF8.GetBytes(identity)).AsSpan(0, 16));
        }

        if (string.IsNullOrWhiteSpace(focus.StudyDateKey))
            focus.StudyDateKey = StorageService.GetStudyDateKey(focus.StartedUtc);
        if (focus.Ratio <= 0)
            focus.Ratio = GetFocusRatio();

        long earnedBreakMs = _storage.Settings.VaultEnabled ? (long)(focus.FocusDurationMs / focus.Ratio) : 0;
        var (saved, firstBloodBonus) = _storage.CommitFocusSession(focus, recordSession: true, earnedBreakMs,
            LocalNow);
        _storage.ClearActiveFocusCheckpoint();
        if (!saved)
            return null;
        if (firstBloodBonus.HasValue)
            NotifyFirstBloodUnlocked(firstBloodBonus.Value);

        App.Log($"[TimerEngine] Recovered interrupted focus session: {FormatMinutes(focus.FocusDurationMs)} on {focus.StudyDateKey} (+{FormatMinutes(earnedBreakMs)} to Vault).");
        return focus;
    }

    private void OnTimerTick(object? sender, EventArgs e)
    {
        if (CurrentState == TimerState.Focus)
        {
            long focusMs = _sessionTimer.FocusMs;
            if (focusMs >= MinFocusToSaveMs)
            {
                CheckFirstBloodProgress(focusMs);
                if (!_lastCheckpointAt.HasValue ||
                    _clock.GetElapsedTime(_lastCheckpointAt.Value).TotalMilliseconds >= CheckpointIntervalMs)
                {
                    SaveFocusCheckpoint(UtcNow);
                }
            }
        }
        else if (CurrentState == TimerState.Break && _sessionTimer.BreakRemainingMs <= 0)
        {
            if (!TryCommitBreak(_sessionTimer.BreakAllocationMs, bankedMs: 0))
            {
                Tick?.Invoke();
                return;
            }

            _activeSessionId = null;
            if (_storage.Settings.DriftTrackingEnabled || _storage.Settings.NonNeutralModeEnabled)
            {
                _sessionTimer.StartDrift(-_sessionTimer.BreakRemainingMs);
                BreakFinished?.Invoke();
                NotificationRequested?.Invoke("Break Ended", "Time to get back in the flow! (Drift tracking started)");
            }
            else
            {
                _sessionTimer.EnterIdle();
                if (IsFirstBloodUnlocked)
                {
                    _timer.Stop();
                }
                BreakFinished?.Invoke();
                NotificationRequested?.Invoke("Break Complete", "Time to get back in the flow! Press Alt+X when ready.");
            }
            StateChanged?.Invoke();
        }
        else if (CurrentState == TimerState.Idle && IsFirstBloodUnlocked)
        {
            _timer.Stop();
            return;
        }
        else if (CurrentState == TimerState.Paused)
        {
            return;
        }

        Tick?.Invoke();
    }

    public string GetFormattedDisplayTime() => CurrentState switch
    {
        TimerState.Focus or TimerState.Paused => FormatTime(TimeSpan.FromMilliseconds(_sessionTimer.FocusMs)),
        TimerState.Break => FormatTime(TimeSpan.FromMilliseconds(GetRemainingBreakMs())),
        TimerState.Drift => "-" + FormatTime(TimeSpan.FromMilliseconds(_sessionTimer.DriftMs)),
        _ => "00:00"
    };

    public long GetCurrentFocusMs() => _sessionTimer.FocusMs;

    public long GetRemainingBreakMs() => Math.Max(0, _sessionTimer.BreakRemainingMs);

    public long GetElapsedBreakMs() => _sessionTimer.BreakAllocationMs - GetRemainingBreakMs();

    public long GetCurrentDriftMs() => _sessionTimer.DriftMs;

    public ScheduledTestItem? GetActiveOrBreachedTest()
    {
        var testId = _storage.Data.ActiveScheduledTestId;
        if (!string.IsNullOrEmpty(testId))
        {
            var found = _storage.GetScheduledTests().Find(t => t.Id == testId);
            if (found != null) return found;
        }

        if (_storage.Data.IsReactorMeltdownActive || _storage.Data.MeltdownGraceExpiryUtc.HasValue)
        {
            return _storage.GetScheduledTests().FindLast(t => t.State == TestState.Breached);
        }

        return _storage.GetScheduledTests().FindLast(t => t.State == TestState.Active);
    }

    public bool StartExamAttempt(string testId)
    {
        if (!_storage.Settings.TestArenaEnabled) return false;
        var test = _storage.GetScheduledTests().Find(t => t.Id == testId);
        if (test == null) return false;

        // 1. Settle any prior casual focus BEFORE activating the test ID
        if (!TrySettleCurrentSession(bankRemainingToVault: true))
            return false;

        // 2. Set test active
        test.State = TestState.Active;
        test.TestLaunched = true;
        _storage.UpdateScheduledTest(test);

        _storage.Data.ActiveScheduledTestId = test.Id;
        _storage.SetMeltdownState(false, null);
        _storage.SaveData();

        // 3. Start fresh exam focus session
        StartFocus();
        ExamAttemptStarted?.Invoke(test);
        return true;
    }

    public void FinishExamAttempt(string? testId = null)
    {
        testId ??= _storage.Data.ActiveScheduledTestId;
        var test = !string.IsNullOrEmpty(testId)
            ? _storage.GetScheduledTests().Find(t => t.Id == testId)
            : GetActiveOrBreachedTest();

        long durationMs = GetCurrentFocusMs();

        if (!TrySettleCurrentSession(bankRemainingToVault: true))
            return;

        _sessionTimer.EnterIdle();
        _activeSessionId = null;
        _timer.Stop();
        StateChanged?.Invoke();
        Tick?.Invoke();

        if (test != null)
        {
            test.ActualFocusDurationMs = Math.Max(test.ActualFocusDurationMs, durationMs);
            _storage.UpdateScheduledTest(test);
            TestCompletedPromptRequested?.Invoke(test, test.ActualFocusDurationMs);
        }
        else if (!string.IsNullOrEmpty(_storage.Data.ActiveScheduledTestId))
        {
            _storage.Data.ActiveScheduledTestId = null;
            _storage.SaveData();
        }
    }

    public void ReigniteActiveTest()
    {
        var test = GetActiveOrBreachedTest();
        if (test == null) return;

        if (!StartExamAttempt(test.Id)) return;

        BrowserLauncher.LaunchFullscreenTest(test.TestUrl);
        NotificationRequested?.Invoke("Exam Resumed ⚔️", "Focus timer active.");
    }

    public void SnoozeActiveTest(int minutes = 5)
    {
        var test = GetActiveOrBreachedTest();
        if (test != null)
        {
            test.ScheduledTime = LocalNow.AddMinutes(minutes);
            test.State = TestState.Scheduled;
            test.PreFlightLaunched = false;
            test.TestLaunched = false;
            _storage.UpdateScheduledTest(test);
        }

        _storage.Data.ActiveScheduledTestId = null;
        _storage.SetMeltdownState(false, null);
        _storage.SaveData();
        NotificationRequested?.Invoke("Test Snoozed ⏳", $"Rescheduled to start in {minutes} minutes ({LocalNow.AddMinutes(minutes):hh:mm tt}).");
    }

    public void ClearMeltdownManual()
    {
        var test = GetActiveOrBreachedTest();
        if (test != null && test.State == TestState.Breached)
        {
            test.State = TestState.Completed;
            test.CompletedAt = UtcNow;
            if (string.IsNullOrEmpty(test.Score)) test.Score = "Reset (Dev Mode)";
            _storage.UpdateScheduledTest(test);
        }

        _storage.Data.ActiveScheduledTestId = null;
        _storage.SetMeltdownState(false, null);
        _storage.SaveData();
        NotificationRequested?.Invoke("Hazard Cleared 🛠", "Meltdown status reset. Interface normal.");
    }

    public void CompleteTestDebrief(string? testId, string? score, string? notes, string? pdfPath = null)
    {
        ScheduledTestItem? test = null;
        if (!string.IsNullOrEmpty(testId))
        {
            test = _storage.GetScheduledTests().Find(t => t.Id == testId);
        }
        test ??= GetActiveOrBreachedTest();

        if (test != null)
        {
            test.Score = score?.Trim();
            test.Notes = notes?.Trim();

            // Archive copy to %APPDATA%\Flowmodoro\Scorecards
            if (!string.IsNullOrWhiteSpace(pdfPath) && File.Exists(pdfPath))
            {
                try
                {
                    string scorecardsDir = Path.Combine(_storage.DataDirectory, "Scorecards");
                    Directory.CreateDirectory(scorecardsDir);

                    string timestamp = LocalNow.ToString("yyyyMMdd_HHmmss");
                    string safeFileName = $"{test.Id}_{timestamp}_{Path.GetFileName(pdfPath)}";
                    string destinationPath = Path.Combine(scorecardsDir, safeFileName);
                    if (!string.Equals(pdfPath, destinationPath, StringComparison.OrdinalIgnoreCase))
                    {
                        File.Copy(pdfPath, destinationPath, overwrite: true);
                    }
                    test.ResultPdfPath = destinationPath;
                }
                catch
                {
                    test.ResultPdfPath = pdfPath.Trim();
                }
            }
            else
            {
                test.ResultPdfPath = pdfPath?.Trim();
            }

            test.State = TestState.Completed;
            test.CompletedAt = UtcNow;
            _storage.UpdateScheduledTest(test);
        }
        _storage.Data.ActiveScheduledTestId = null;
        _storage.SetMeltdownState(false, null);
        _storage.SaveData();
        NotificationRequested?.Invoke("Scorecard Saved ✓", "Your test results have been logged to Test Arena History.");
    }

    private void OnSchedulerTick(object? sender, EventArgs e)
    {
        ProcessStudyDay();
        if (_storage.Settings.TestArenaEnabled)
        {
            _examScheduler.Process(LocalNow, UtcNow);
        }
    }

    internal bool ProcessStudyDay()
    {
        string studyDateKey = StorageService.GetStudyDateKey(LocalNow);
        if (studyDateKey == _activeStudyDateKey)
            return false;

        _storage.CheckAndPerformTodoRollover(studyDateKey, UtcNow);
        _activeStudyDateKey = studyDateKey;
        ResetWakeTime();
        StudyDayChanged?.Invoke();
        return true;
    }

    private static string FormatTime(TimeSpan ts)
    {
        if (ts.TotalHours >= 1)
        {
            return $"{(int)ts.TotalHours:D2}:{ts.Minutes:D2}:{ts.Seconds:D2}";
        }
        return $"{ts.Minutes:D2}:{ts.Seconds:D2}";
    }
}
